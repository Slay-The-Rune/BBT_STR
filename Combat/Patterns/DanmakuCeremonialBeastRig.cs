using Godot;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// 横冲直撞里的鹿：位置、动画、碰撞形状。
/// <para>
/// 位置：鹿的 Spine 节点按 <see cref="Place"/> 搬。d=0 / d=1 只给横向，纵向留在原位；d=2 连撞另给纵向。
/// </para>
/// <para>
/// 动画：照原版播 <c>Plow</c>（冲撞）、<c>PlowHit</c>（受伤）、<c>EndPlow</c>（收步）。
/// 原版的位移在骨架里：<c>plow</c> / <c>plow_end</c> 给 <c>root_adjust</c> 骨骼打横向关键帧，
/// 再用 <c>plow_start_const</c> / <c>plow_end_const</c> 两个变换约束把它拽到场景里钉死的目标点。
/// 这里接 SpineSprite 的 <c>before_world_transforms_change</c>（动画已套用、世界矩阵还没算）：
/// 每帧把 <c>root_adjust</c> 的平移清零、两个约束的混合清零，只去掉这段位移，身体动作照旧。
/// 奔跑段这根位移是停住的（约 -546），清掉以后画出来的姿势不变。
/// <c>plow_end</c> 开头会把每个槽的附件清掉；鹿还被钉在框里，网格就没有像素。失败收步才把摆好姿势的附件补回去。
/// </para>
/// <para>
/// 碰撞：用 <see cref="DanmakuCeremonialBeastHitShape"/>（从原版骨架和贴图生成，按贴图透明度只留不透明的部分），
/// 每帧按骨骼当前世界矩阵蒙皮成屏幕坐标；控制台 <c>hb</c> 开着时画出来。别的怪（<c>dm</c> 借用时）退回成立绘包围盒。
/// </para>
/// </summary>
internal sealed partial class DanmakuCeremonialBeastRig
{
    /// <summary>常开碰撞形状调试画（不用 <c>hb</c> 也画）。平时用控制台 <c>hb</c> 开关。</summary>
    private const bool DebugDrawHitShape = false;

    private static readonly Color DebugFill = new(1f, 0.1f, 0.85f, 0.5f);

    private static readonly Color DebugBounds = new(1f, 0.15f, 0.15f, 0.9f);

    private const string RootMotionBone = "root_adjust";

    private static readonly string[] RootMotionConstraints = ["plow_start_const", "plow_end_const"];

    private const string ChargeTrigger = "Plow";

    private const string EndChargeTrigger = "EndPlow";

    private const string BeastHurtTrigger = "PlowHit";

    private const string GenericHurtTrigger = "Hit";

    private const string ChargeAnim = "plow";

    private const string EndChargeAnim = "plow_end";

    private readonly NCreature _node;

    private readonly Creature _creature;

    private readonly Node2D _body;

    private readonly bool _isBeast;

    private readonly Vector2 _homeGlobal;

    private readonly int _homeZ;

    private readonly bool _homeZRelative;

    private readonly Color _homeModulate;

    private readonly MegaSkeleton? _skeleton;

    private readonly List<MegaSpineBinding> _bindings = new();

    private readonly GodotObject? _rootBone;

    private readonly GodotObject[] _constraints;

    /// <summary>形状用到的骨骼，下标对应 <see cref="DanmakuCeremonialBeastHitShape.Bones"/>；找不到的为 null。</summary>
    private readonly GodotObject?[] _shapeBones;

    private readonly float[] _boneMatrix;

    /// <summary>蒙皮后的源顶点（屏幕坐标）。</summary>
    private readonly Vector2[] _srcVerts;

    /// <summary>判定块顶点（屏幕坐标），<see cref="DanmakuCeremonialBeastHitShape.Triangles"/> 指向这里。</summary>
    private readonly Vector2[] _verts;

    private Color[]? _debugColors;

    /// <summary>非仪式兽时的形状：相对节点原位的立绘包围盒。</summary>
    private readonly Rect2 _fallbackRect;

    private readonly Callable _neutralizeCallable;

    private bool _hooked;

    private bool _unhookWhenSettled;

    private bool _lifted;

    /// <summary>失败收步（<c>plow_end</c>）期间才拦根骨缩成 0。成功的 <c>PlowHit</c> 不走。</summary>
    private bool _guardRootScale;

    /// <summary>这一帧回调里已经问过的动画名。没问过是空串，冲撞奔跑段不要为了探针再去包一层动画状态。</summary>
    private string _rootHookAnim = "";

    /// <summary>骨架 <c>get_slots</c> 的结果留着。每帧再要一次会反复 Connect <c>_internal_spine_objects_invalidated</c>。</summary>
    private Godot.Collections.Array? _slotCache;

    /// <summary>
    /// 失败收步用的动画状态，只取一次。
    /// <c>TryGetAnimationState</c> 用完即释放会把 <see cref="DanmakuWorldSlowMotion"/> 设上的倍率冲掉，所以这里留着不释放。
    /// </summary>
    private GodotObject? _heldAnimState;

    /// <summary>附件被动画清光、又补回摆好姿势的次数。失败探针的 <c>slotFix</c> 打这个。</summary>
    private int _slotRestores;

    private bool _slotRestoreNoted;

    /// <summary>失败接触后补刷一次姿势。只补一帧，避免 <c>update(0)</c> 在动画收尾时把轨道清掉。</summary>
    private bool _catchUpPose;

    /// <summary><see cref="Lift"/> 传入的绝对层级。收步重排网格后还要再钉一次。</summary>
    private int _liftZ;

    private bool _liftReapplyQueued;

    /// <summary>补刷骨架时不要再预约一次，否则延后调用会套住自己。</summary>
    private bool _suppressLiftQueue;

    #region BeastFailDiag
    // 临时探针的声明。实现在 DanmakuCeremonialBeastRig.FailDiag.cs。
    // 删掉那个文件后，这些没有实现的 partial 方法会连同下面的调用一起被编译器去掉；声明留着即可。
    partial void BeastFailDiag(string where);

    partial void BeastFailDiagHook(string phase);

    partial void BeastFailDiagArm();

    partial void BeastFailDiagWatch(bool on);

    partial void BeastFailDiagDisarm();

    partial void BeastFailDiagNote(string message);
    #endregion

    private readonly Callable _liftReapplyCallable;

    /// <summary>第一次改层级前记下的 z / 相对层级 / 是否画在父节点后面，结束时原样放回。</summary>
    private readonly Dictionary<ulong, LayerHome> _layerHomes = new();

    private Node? _spineNode;

    private float _x;

    private float _y;

    private Rect2 _bounds;

    private bool _shapeValid;

    private Node2D? _debug;

    private DanmakuCeremonialBeastRig(NCreature node, Creature creature, Node2D body, bool isBeast, Rect2 fallbackRect)
    {
        _node = node;
        _creature = creature;
        _body = body;
        _isBeast = isBeast;
        _homeGlobal = body.GlobalPosition;
        _homeZ = body.ZIndex;
        _homeZRelative = body.ZAsRelative;
        _homeModulate = body.Modulate;
        _fallbackRect = fallbackRect;
        _constraints = [];
        _shapeBones = [];
        _boneMatrix = [];
        _srcVerts = [];
        _verts = [];
        _neutralizeCallable = Callable.From<GodotObject>(OnBeforeWorldTransforms);
        _liftReapplyCallable = Callable.From(ReapplyLift);
        if (!isBeast)
            return;

        _skeleton = node.Visuals.SpineBody?.GetSkeleton();
        if (_skeleton == null)
            return;

        _bindings.Add(_skeleton);
        _rootBone = FindBone(RootMotionBone);
        var constraints = new List<GodotObject>();
        foreach (var name in RootMotionConstraints)
        {
            var native = _skeleton.BoundObject.Call("find_transform_constraint", name);
            if (native.AsGodotObject() is { } constraint)
                constraints.Add(constraint);
        }

        _constraints = constraints.ToArray();
        var boneNames = DanmakuCeremonialBeastHitShape.Bones;
        _shapeBones = new GodotObject?[boneNames.Length];
        for (var i = 0; i < boneNames.Length; i++)
            _shapeBones[i] = FindBone(boneNames[i]);

        _boneMatrix = new float[boneNames.Length * 6];
        _srcVerts = new Vector2[DanmakuCeremonialBeastHitShape.VertexStart.Length - 1];
        _verts = new Vector2[DanmakuCeremonialBeastHitShape.PieceSource.Length];
    }

    internal bool IsValid => GodotObject.IsInstanceValid(_node) && GodotObject.IsInstanceValid(_body);

    /// <summary>当前形状的屏幕包围盒（<see cref="UpdateShape"/> 之后有效）。</summary>
    internal Rect2 Bounds => _bounds;

    internal bool UsesSkeletonShape => _isBeast && _rootBone != null && _shapeBones.Length > 0;

    internal static DanmakuCeremonialBeastRig? TryCreate(MonsterModel enemy)
    {
        var node = NCombatRoom.Instance?.GetCreatureNode(enemy.Creature);
        if (node == null || !GodotObject.IsInstanceValid(node))
            return null;

        var body = node.Body;
        if (body == null || !GodotObject.IsInstanceValid(body))
            return null;

        var bounds = GodotObject.IsInstanceValid(node.Visuals.Bounds) ? node.Visuals.Bounds.GetGlobalRect() : default;
        var fallback = new Rect2(bounds.Position - body.GlobalPosition, bounds.Size);
        var rig = new DanmakuCeremonialBeastRig(node, enemy.Creature, body, enemy is CeremonialBeast, fallback);
        if (!rig.UsesSkeletonShape && (fallback.Size.X < 1f || fallback.Size.Y < 1f))
        {
            rig.Dispose();
            return null;
        }

        var found = rig._shapeBones.Count(b => b != null);
        DanmakuCeremonialBeastPlowPattern.Log(
            $"rig beast={rig._isBeast} rootBone={rig._rootBone != null} constraints={rig._constraints.Length} shapeBones={found}/{rig._shapeBones.Length} home=({rig._homeGlobal.X:0.0},{rig._homeGlobal.Y:0.0}) scale={body.GlobalScale.X:0.000}");
        rig.Hook();
        rig.UpdateShape();
        rig.BeastFailDiagArm();
        rig.BeastFailDiag("create");
        return rig;
    }

    /// <summary>
    /// 抬到战斗框和暗幕上面画（绝对层级）。平时只抬身体，网格靠继承。
    /// 失败收步再把 Spine 精灵和网格钉成绝对层级。这是已有行为，不是这次确认过的原因。
    /// </summary>
    internal void Lift(int zIndex)
    {
        if (!IsValid)
        {
            BeastFailDiag("lift-invalid");
            return;
        }

        _liftZ = zIndex;
        _lifted = true;
        PinBody();
        BeastFailDiag("lift");
    }

    /// <summary>
    /// 鹿相对原位的位移。往左为负。<paramref name="jitter"/> 只给顿帧抖动用。
    /// 不传 <paramref name="y"/> 时纵向保持原位（d=0 / d=1）。d=2 连撞用 <paramref name="y"/> 跟灵魂高度。
    /// </summary>
    internal void Place(float x, Vector2 jitter = default) => Place(x, 0f, jitter);

    internal void Place(float x, float y, Vector2 jitter = default)
    {
        _x = x;
        _y = y;
        if (IsValid)
            _body.GlobalPosition = _homeGlobal + new Vector2(x, y) + jitter;
    }

    /// <summary>闪白（0 原色，1 接近纯白），冲之前的警告用。</summary>
    internal void SetFlash(float weight)
    {
        if (!IsValid)
            return;

        var w = Mathf.Clamp(weight, 0f, 1f);
        _body.Modulate = _homeModulate.Lerp(new Color(2.6f, 2.6f, 2.6f, _homeModulate.A), w);
    }

    internal void PlayCharge()
    {
        // 下一撞开始：不再补刷 plow_end。网格若已钉成绝对层级，就留到 Restore，避免中途放回 z=0 再闪一次。
        _guardRootScale = false;
        _catchUpPose = false;
        // 冲撞和橙魂 CG 不再挂绘制前探针，也不在清根位移的回调里读动画状态。
        BeastFailDiagWatch(false);
        if (IsValid)
            _node.SetAnimationTrigger(_isBeast ? ChargeTrigger : GenericHurtTrigger);
        BeastFailDiag("PlayCharge");
    }

    /// <summary>原版受伤：仪式兽是 <c>PlowHit</c>（任意状态进 <c>hurt</c>，播完回 <c>idle_loop</c>）。</summary>
    internal void PlayHurt()
    {
        _guardRootScale = false;
        _catchUpPose = false;
        BeastFailDiagWatch(false);
        if (IsValid)
            _node.SetAnimationTrigger(_isBeast ? BeastHurtTrigger : GenericHurtTrigger);
        BeastFailDiag("PlayHurt");
    }

    /// <summary>
    /// 冲过头或拼刀失败之后收步（<c>plow_end</c>，播完回待机）。位移照样被清掉。
    /// 失败收步仍会在绘制前走已有的 <see cref="ReapplyLift"/>。看见什么以 <c>[BeastFailDiag]</c> 为准。
    /// </summary>
    internal void PlayEndCharge()
    {
        if (!IsValid || !_isBeast)
        {
            BeastFailDiag(!IsValid ? "PlayEndCharge-invalid" : "PlayEndCharge-notbeast");
            return;
        }

        _guardRootScale = true;
        _catchUpPose = true;
        _node.SetAnimationTrigger(EndChargeTrigger);
        // 在骨架回调外面先把槽数组和动画状态留下。回调里再取会把包装对象标成失效。
        _ = SlotCache();
        _ = HoldAnimState();
        BeastFailDiagWatch(true);
        BeastFailDiag("PlayEndCharge");
    }

    /// <summary>
    /// 按骨骼当前世界矩阵算出这一帧的碰撞形状（屏幕坐标）。骨骼是上一次 Spine 更新的姿势，节点位置是刚放的。
    /// </summary>
    internal void UpdateShape()
    {
        _shapeValid = false;
        if (!IsValid)
            return;

        var xf = _body.GetGlobalTransform();
        if (!UsesSkeletonShape)
        {
            var r = new Rect2(_homeGlobal + new Vector2(_x, _y) + _fallbackRect.Position, _fallbackRect.Size);
            _bounds = r;
            _shapeValid = true;
            RedrawDebug();
            return;
        }

        for (var i = 0; i < _shapeBones.Length; i++)
        {
            var bone = _shapeBones[i];
            var o = i * 6;
            if (bone == null || !GodotObject.IsInstanceValid(bone))
            {
                _boneMatrix[o] = 0f;
                _boneMatrix[o + 1] = 0f;
                _boneMatrix[o + 2] = 0f;
                _boneMatrix[o + 3] = 0f;
                _boneMatrix[o + 4] = 0f;
                _boneMatrix[o + 5] = 0f;
                continue;
            }

            _boneMatrix[o] = bone.Call("get_a").AsSingle();
            _boneMatrix[o + 1] = bone.Call("get_b").AsSingle();
            _boneMatrix[o + 2] = bone.Call("get_c").AsSingle();
            _boneMatrix[o + 3] = bone.Call("get_d").AsSingle();
            _boneMatrix[o + 4] = bone.Call("get_world_x").AsSingle();
            _boneMatrix[o + 5] = bone.Call("get_world_y").AsSingle();
        }

        var starts = DanmakuCeremonialBeastHitShape.VertexStart;
        var infBone = DanmakuCeremonialBeastHitShape.InfluenceBone;
        var xyw = DanmakuCeremonialBeastHitShape.InfluenceXyw;
        for (var v = 0; v < _srcVerts.Length; v++)
        {
            var sx = 0f;
            var sy = 0f;
            for (var k = starts[v]; k < starts[v + 1]; k++)
            {
                var o = infBone[k] * 6;
                var lx = xyw[k * 3];
                var ly = xyw[k * 3 + 1];
                var w = xyw[k * 3 + 2];
                sx += w * (_boneMatrix[o] * lx + _boneMatrix[o + 1] * ly + _boneMatrix[o + 4]);
                sy += w * (_boneMatrix[o + 2] * lx + _boneMatrix[o + 3] * ly + _boneMatrix[o + 5]);
            }

            // spine-godot 启动时 Bone::setYDown(true)：骨骼世界矩阵本来就是 Y 朝下的 SpineSprite 本地坐标，不能再翻。
            _srcVerts[v] = xf * new Vector2(sx, sy);
        }

        // 判定块顶点：蒙皮在源三角形内是线性的，按重心坐标插值就是精确位置。
        var src = DanmakuCeremonialBeastHitShape.SourceTriangles;
        var pieceSource = DanmakuCeremonialBeastHitShape.PieceSource;
        var bary = DanmakuCeremonialBeastHitShape.PieceBary;
        var min = new Vector2(float.MaxValue, float.MaxValue);
        var max = new Vector2(float.MinValue, float.MinValue);
        for (var v = 0; v < _verts.Length; v++)
        {
            var t = pieceSource[v] * 3;
            var a = _srcVerts[src[t]];
            var b1 = bary[v * 2];
            var b2 = bary[v * 2 + 1];
            var p = a + b1 * (_srcVerts[src[t + 1]] - a) + b2 * (_srcVerts[src[t + 2]] - a);
            _verts[v] = p;
            min = new Vector2(Mathf.Min(min.X, p.X), Mathf.Min(min.Y, p.Y));
            max = new Vector2(Mathf.Max(max.X, p.X), Mathf.Max(max.Y, p.Y));
        }

        _bounds = new Rect2(min, max - min);
        _shapeValid = _verts.Length > 0;
        RedrawDebug();
    }

    /// <summary>形状和矩形有没有重叠（矩形是屏幕坐标，扫掠由调用方把矩形拉长）。</summary>
    internal bool Overlaps(Rect2 rect) => Overlaps(rect, out _);

    /// <summary>同上；<paramref name="tested"/> 是过了包围盒粗筛、真正做了分离轴测试的三角形数，日志用。</summary>
    internal bool Overlaps(Rect2 rect, out int tested)
    {
        tested = 0;
        if (!_shapeValid || !_bounds.Intersects(rect, includeBorders: true))
            return false;

        if (!UsesSkeletonShape)
            return true;

        var tris = DanmakuCeremonialBeastHitShape.Triangles;
        for (var i = 0; i + 2 < tris.Length; i += 3)
        {
            var a = _verts[tris[i]];
            var b = _verts[tris[i + 1]];
            var c = _verts[tris[i + 2]];
            if (Mathf.Max(a.X, Mathf.Max(b.X, c.X)) < rect.Position.X
                || Mathf.Min(a.X, Mathf.Min(b.X, c.X)) > rect.End.X
                || Mathf.Max(a.Y, Mathf.Max(b.Y, c.Y)) < rect.Position.Y
                || Mathf.Min(a.Y, Mathf.Min(b.Y, c.Y)) > rect.End.Y)
                continue;

            tested++;
            if (TriangleOverlapsRect(a, b, c, rect))
                return true;
        }

        return false;
    }

    /// <summary>冻住 / 放开鹿自己的 Spine（顿帧用）。放慢期间别调，放慢由 <see cref="DanmakuWorldSlowMotion"/> 管。</summary>
    internal void SetSpineTimeScale(float scale)
    {
        if (!IsValid)
            return;

        using var state = _node.Visuals.SpineBody?.TryGetAnimationState();
        state?.SetTimeScale(scale);
    }

    /// <summary>
    /// 形状在 [<paramref name="top"/>, <paramref name="bottom"/>] 这条横带里最靠左的 X，也就是正对着心的那一截前缘。
    /// 横带里没有鹿的部分时返回 false。
    /// </summary>
    internal bool TryLeadInBand(float top, float bottom, out float leadX)
    {
        leadX = float.MaxValue;
        if (!_shapeValid || _bounds.End.Y < top || _bounds.Position.Y > bottom)
            return false;

        if (!UsesSkeletonShape)
        {
            leadX = _bounds.Position.X;
            return true;
        }

        var tris = DanmakuCeremonialBeastHitShape.Triangles;
        for (var i = 0; i + 2 < tris.Length; i += 3)
        {
            var a = _verts[tris[i]];
            var b = _verts[tris[i + 1]];
            var c = _verts[tris[i + 2]];
            if (Mathf.Max(a.Y, Mathf.Max(b.Y, c.Y)) < top || Mathf.Min(a.Y, Mathf.Min(b.Y, c.Y)) > bottom)
                continue;

            if (Mathf.Min(a.X, Mathf.Min(b.X, c.X)) >= leadX)
                continue;

            leadX = Mathf.Min(leadX, MinXInBand(a, b, top, bottom));
            leadX = Mathf.Min(leadX, MinXInBand(b, c, top, bottom));
            leadX = Mathf.Min(leadX, MinXInBand(c, a, top, bottom));
        }

        return leadX < float.MaxValue;
    }

    /// <summary>位置、层级复原；动画还在冲撞里时收步，等它离开 <c>plow</c>/<c>plow_end</c> 再松开清位移的钩子，免得最后一帧跳走。</summary>
    internal void Restore()
    {
        BeastFailDiag("restore");
        BeastFailDiagDisarm();
        FreeDebug();
        var lifted = _lifted;
        _lifted = false;
        _guardRootScale = false;
        _catchUpPose = false;
        ReleaseLift();
        if (!IsValid)
        {
            Unhook();
            Dispose();
            return;
        }

        _x = 0f;
        _y = 0f;
        _body.GlobalPosition = _homeGlobal;
        _body.Modulate = _homeModulate;
        if (lifted)
        {
            _body.ZIndex = _homeZ;
            _body.ZAsRelative = _homeZRelative;
        }

        if (!_hooked)
        {
            Dispose();
            return;
        }

        if (CurrentAnimation() == ChargeAnim && !_creature.IsDead)
            _node.SetAnimationTrigger(EndChargeTrigger);

        _unhookWhenSettled = true;
        if (!IsInRootMotionAnimation())
            Unhook();
    }

    private void Hook()
    {
        if (!UsesSkeletonShape || _node.Visuals.SpineBody is not { } sprite)
            return;

        _hooked = sprite.ConnectBeforeWorldTransformsChange(_neutralizeCallable) == Error.Ok;
    }

    private void Unhook()
    {
        if (!_hooked)
            return;

        _hooked = false;
        _unhookWhenSettled = false;
        if (IsValid && _node.Visuals.SpineBody is { } sprite)
            sprite.DisconnectBeforeWorldTransformsChange(_neutralizeCallable);

        Dispose();
    }

    /// <summary>
    /// 动画已套用、世界矩阵还没算：清掉原版的整体平移。失败收步再预约绘制前的补刷和钉层。
    /// 奔跑段和橙魂 CG 只做清平移和清约束，不读动画状态、不碰槽。每帧包一层动画状态会把放慢倍率冲掉，跑起来一抽一抽。
    /// </summary>
    private void OnBeforeWorldTransforms(GodotObject _)
    {
        if (_rootBone != null && GodotObject.IsInstanceValid(_rootBone))
        {
            // 动画名只在失败收步、从已经留下的状态上读。
            _rootHookAnim = "";
            if (_guardRootScale)
            {
                _rootHookAnim = HeldAnimName();
                BeastFailDiagHook("pre");
            }

            _rootBone.Call("set_x", 0f);
            _rootBone.Call("set_y", 0f);
            // plow_end 期间若根骨缩到接近 0，仍按原逻辑抬回 1。探针记下 pre/post。
            // 只认 plow_end，免得冲撞或成功的 PlowHit 被改比例。
            if (_rootHookAnim == EndChargeAnim)
                KeepRootScale();
            if (_guardRootScale)
            {
                BeastFailDiagHook("post");
                try
                {
                    // 收步开头动画会把附件清光，鹿还在框里。有任何一个附件就不动。
                    RestoreSlotsIfCleared();
                }
                catch
                {
                    // 补附件失败也不能挡住清约束。这一帧顶多还是没像素。
                }
            }
        }

        foreach (var constraint in _constraints)
        {
            if (!GodotObject.IsInstanceValid(constraint))
                continue;

            constraint.Call("set_mix_rotate", 0f);
            constraint.Call("set_mix_x", 0f);
            constraint.Call("set_mix_y", 0f);
        }

        // 这次回调还在 sort_slot_nodes 之前，动画树也可能更晚才把 plow_end 套上。
        // 失败收步才延后到本帧 _process 结束（绘制之前）再补刷并钉层级。冲撞和成功不额外改子节点。
        if (_lifted && _guardRootScale && !_suppressLiftQueue)
            QueueReapplyLift();

        if (_unhookWhenSettled && !IsInRootMotionAnimation())
            Callable.From(Unhook).CallDeferred();
    }

    /// <summary>
    /// 拼刀失败才切 <c>plow_end</c>（成功是 <c>PlowHit</c>）。橙魂框内底是不透明黑。
    /// 接触后鹿的有效层级已经在框上面，网格也没有落到框下；看不见是因为这段动画把槽附件清光了。
    /// 钉层留着，补回附件之后像素仍画在框上。成功路径不钉子节点，斩痕仍在鹿上面。
    /// </summary>
    private void QueueReapplyLift()
    {
        if (_liftReapplyQueued)
            return;

        _liftReapplyQueued = true;
        _liftReapplyCallable.CallDeferred();
    }

    private void ReapplyLift()
    {
        _liftReapplyQueued = false;
        if (!_lifted || !IsValid)
            return;

        BeastFailDiag("reapply-before");
        try
        {
            // 补刷放在钉层级之前：sort_slot_nodes 会把网格的 ShowBehindParent 重新打开。
            // 只补接触后的第一帧。每帧 update(0) 会在 plow_end 播完时把轨道清掉。
            if (_catchUpPose)
            {
                _catchUpPose = false;
                CatchUpPose();
            }

            if (!_lifted || !IsValid)
                return;

            PinBody();
            if (!_guardRootScale)
                return;

            var sprite = SpineSpriteNode() ?? (Node)_body;
            if (sprite is CanvasItem spriteItem && spriteItem != _body)
                PinAboveBox(spriteItem);
            if (sprite != null)
                PinChildren(sprite, 0);
        }
        finally
        {
            BeastFailDiag("reapply-after");
        }
    }

    /// <summary>跟原来的 <see cref="Lift"/> 一样，只抬身体。子节点靠继承，成功路径不改它们。</summary>
    private void PinBody()
    {
        if (!GodotObject.IsInstanceValid(_body))
            return;

        if (_body.ZAsRelative)
            _body.ZAsRelative = false;
        if (_body.ZIndex != _liftZ)
            _body.ZIndex = _liftZ;
    }

    private void PinChildren(Node node, int depth)
    {
        if (depth > 5 || !GodotObject.IsInstanceValid(node))
            return;

        foreach (var child in node.GetChildren())
        {
            if (!GodotObject.IsInstanceValid(child))
                continue;

            if (child is CanvasItem canvas)
                PinAboveBox(canvas);
            PinChildren(child, depth + 1);
        }
    }

    /// <summary>
    /// delta 0：不推进动画时间，只把已经套上的姿势再过一遍清根位移的钩子，并刷新网格。
    /// <para>
    /// <c>MegaSprite</c> 是绑定包装，不是 <c>GodotObject</c>。写成 <c>is GodotObject</c> 会 CS8121，整份工程编不过，
    /// 这条补刷（以及同一个方法里的钉层）就不会进游戏。真正的 SpineSprite 在 <c>BoundObject</c> 上。
    /// </para>
    /// </summary>
    private void CatchUpPose()
    {
        BeastFailDiag("catch-before");
        var target = SpineRuntimeObject();
        if (target == null || !GodotObject.IsInstanceValid(target) || !target.HasMethod("update_skeleton"))
        {
            BeastFailDiag("catch:skip");
            return;
        }

        _suppressLiftQueue = true;
        var result = "ok";
        try
        {
            target.Call("update_skeleton", 0f);
        }
        catch (Exception ex)
        {
            var msg = ex.Message ?? "";
            if (msg.Length > 120)
                msg = msg.Substring(0, 120);
            result = "ex " + ex.GetType().Name + " " + msg.Replace('\n', ' ').Replace('\r', ' ');
        }
        finally
        {
            _suppressLiftQueue = false;
        }

        BeastFailDiag("catch:" + result);
    }

    /// <summary>SpineSprite 的 Godot 对象。<see cref="MegaCrit.Sts2.Core.Bindings.MegaSpine.MegaSprite"/> 用 <c>BoundObject</c> 指向它。</summary>
    private GodotObject? SpineRuntimeObject()
    {
        try
        {
            GodotObject? bound = null;
            if (_node.Visuals.SpineBody?.BoundObject is GodotObject obj && GodotObject.IsInstanceValid(obj))
                bound = obj;

            Node? found = null;
            try
            {
                found = SpineSpriteNode();
            }
            catch
            {
                found = null;
            }

            if (bound != null && IsSpineSpriteClass(bound) && bound.HasMethod("update_skeleton"))
                return bound;
            if (found != null && GodotObject.IsInstanceValid(found) && found.HasMethod("update_skeleton"))
                return found;
            if (bound != null && bound.HasMethod("update_skeleton"))
                return bound;
            return found != null && GodotObject.IsInstanceValid(found) ? found : bound;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsSpineSpriteClass(GodotObject obj)
    {
        try
        {
            return obj.GetClass() == "SpineSprite" || obj.IsClass("SpineSprite");
        }
        catch
        {
            return false;
        }
    }

    private void PinAboveBox(CanvasItem item)
    {
        if (!GodotObject.IsInstanceValid(item))
            return;

        var id = item.GetInstanceId();
        if (!_layerHomes.TryGetValue(id, out var home))
        {
            home = new LayerHome
            {
                Z = item.ZIndex,
                Relative = item.ZAsRelative,
                Behind = item.ShowBehindParent,
            };
            _layerHomes[id] = home;
        }

        // 相对偏移留着，阴影之类仍可略靠后，但最低停在抬层 -8（仍高于被抬起的框 3001），
        // 最高抬层 +1（斩痕在 BeastZ+2）。绝对层级不靠父节点继承。
        var z = home.Relative ? _liftZ + home.Z : Mathf.Max(home.Z, _liftZ);
        if (z < _liftZ - 8)
            z = _liftZ - 8;
        if (z > _liftZ + 1)
            z = _liftZ + 1;

        if (item.ShowBehindParent)
            item.ShowBehindParent = false;
        if (item.ZAsRelative)
            item.ZAsRelative = false;
        if (item.ZIndex != z)
            item.ZIndex = z;
    }

    private void ReleaseLift()
    {
        _liftReapplyQueued = false;
        foreach (var (id, home) in _layerHomes)
        {
            var obj = GodotObject.InstanceFromId(id);
            if (obj is not CanvasItem item || !GodotObject.IsInstanceValid(item))
                continue;

            item.ZIndex = home.Z;
            item.ZAsRelative = home.Relative;
            item.ShowBehindParent = home.Behind;
        }

        _layerHomes.Clear();
        _spineNode = null;
    }

    /// <summary>
    /// 失败收步把每个槽的附件都清掉时，网格节点还在，但这一帧没有像素。
    /// 补回摆好姿势的附件，骨骼保持动画刚刚套上的样子。不调用会重置骨骼的 <c>set_to_setup_pose</c>。
    /// </summary>
    private void RestoreSlotsIfCleared()
    {
        Godot.Collections.Array? slots = null;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            slots = SlotCache();
            if (slots == null || slots.Count == 0)
                return;

            var invalid = false;
            var any = false;
            for (var i = 0; i < slots.Count; i++)
            {
                GodotObject? slot;
                try
                {
                    slot = slots[i].AsGodotObject();
                }
                catch
                {
                    invalid = true;
                    break;
                }

                if (slot == null || !GodotObject.IsInstanceValid(slot))
                {
                    invalid = true;
                    break;
                }

                if (!slot.HasMethod("get_attachment"))
                    continue;

                var attachment = slot.Call("get_attachment");
                if (attachment.VariantType == Variant.Type.Object && attachment.AsGodotObject() != null)
                {
                    any = true;
                    break;
                }
            }

            if (invalid)
            {
                _slotCache = null;
                slots = null;
                continue;
            }

            if (any)
            {
                _slotRestoreNoted = false;
                return;
            }

            break;
        }

        if (slots == null)
            return;

        var skel = _skeleton?.BoundObject;
        if (skel == null || !GodotObject.IsInstanceValid(skel))
            return;

        var restored = false;
        if (skel.HasMethod("set_slots_to_setup_pose"))
        {
            skel.Call("set_slots_to_setup_pose");
            restored = true;
        }
        else
        {
            for (var i = 0; i < slots.Count; i++)
            {
                var slot = slots[i].AsGodotObject();
                if (slot == null || !slot.HasMethod("set_to_setup_pose"))
                    continue;
                slot.Call("set_to_setup_pose");
                restored = true;
            }
        }

        if (!restored)
            return;

        _slotRestores++;
        if (_slotRestoreNoted)
            return;

        _slotRestoreNoted = true;
        BeastFailDiagNote("slots-restored n=" + _slotRestores.ToString());
    }

    /// <summary>失败收步才取。对象留下，不走会释放包装的 <c>TryGetAnimationState</c>。</summary>
    private GodotObject? HoldAnimState()
    {
        if (_heldAnimState != null && GodotObject.IsInstanceValid(_heldAnimState))
            return _heldAnimState;

        if (_node.Visuals.SpineBody?.BoundObject is not GodotObject sprite
            || !GodotObject.IsInstanceValid(sprite)
            || !sprite.HasMethod("get_animation_state"))
            return null;

        var state = sprite.Call("get_animation_state").AsGodotObject();
        if (state != null && GodotObject.IsInstanceValid(state))
            _heldAnimState = state;
        return _heldAnimState;
    }

    /// <summary>读轨道 0 的动画名。读不到就当不是 <c>plow_end</c>，这一帧不改根骨比例。</summary>
    private string HeldAnimName()
    {
        var state = HoldAnimState();
        if (state == null || !state.HasMethod("get_current"))
            return "";

        try
        {
            var entryVar = state.Call("get_current", 0);
            if (entryVar.VariantType != Variant.Type.Object)
                return "";
            var entry = entryVar.AsGodotObject();
            if (entry == null || !entry.HasMethod("get_animation"))
                return "";
            var animVar = entry.Call("get_animation");
            if (animVar.VariantType != Variant.Type.Object)
                return "";
            var anim = animVar.AsGodotObject();
            if (anim == null || !anim.HasMethod("get_name"))
                return "";
            return anim.Call("get_name").AsString();
        }
        catch
        {
            return "";
        }
    }

    /// <summary>第一次 <c>get_slots</c> 之后一直留着。包装对象一释放就会把骨架标成失效。</summary>
    private Godot.Collections.Array? SlotCache()
    {
        if (_slotCache != null)
        {
            if (_slotCache.Count == 0)
                return _slotCache;
            try
            {
                var first = _slotCache[0].AsGodotObject();
                if (first != null && GodotObject.IsInstanceValid(first))
                    return _slotCache;
            }
            catch
            {
                // 重新取一次。
            }

            _slotCache = null;
        }

        var skel = _skeleton?.BoundObject;
        if (skel == null || !GodotObject.IsInstanceValid(skel) || !skel.HasMethod("get_slots"))
            return null;

        var slotsVar = skel.Call("get_slots");
        if (slotsVar.VariantType != Variant.Type.Array)
            return null;

        _slotCache = slotsVar.AsGodotArray();
        return _slotCache;
    }

    private void KeepRootScale()
    {
        if (_rootBone == null || !_rootBone.HasMethod("get_scale_x") || !_rootBone.HasMethod("set_scale_x"))
            return;

        const float min = 0.02f;
        var sx = _rootBone.Call("get_scale_x").AsSingle();
        if (Mathf.Abs(sx) < min)
            _rootBone.Call("set_scale_x", sx < 0f ? -1f : 1f);

        if (!_rootBone.HasMethod("get_scale_y") || !_rootBone.HasMethod("set_scale_y"))
            return;

        var sy = _rootBone.Call("get_scale_y").AsSingle();
        if (Mathf.Abs(sy) < min)
            _rootBone.Call("set_scale_y", sy < 0f ? -1f : 1f);
    }

    private Node? SpineSpriteNode()
    {
        if (_spineNode != null && GodotObject.IsInstanceValid(_spineNode))
            return _spineNode;

        _spineNode = FindSpineSprite(_body, 0);
        if (_spineNode == null)
            _spineNode = FindSpineSprite(_node.Visuals, 0);

        return _spineNode;
    }

    private static Node? FindSpineSprite(Node node, int depth)
    {
        if (depth > 6 || !GodotObject.IsInstanceValid(node))
            return null;

        if (node.GetClass() == "SpineSprite" || node.IsClass("SpineSprite"))
            return node;

        foreach (var child in node.GetChildren())
        {
            var found = FindSpineSprite(child, depth + 1);
            if (found != null)
                return found;
        }

        return null;
    }

    private readonly struct LayerHome
    {
        internal int Z { get; init; }

        internal bool Relative { get; init; }

        internal bool Behind { get; init; }
    }

    private bool IsInRootMotionAnimation()
    {
        var name = CurrentAnimation();
        return name is ChargeAnim or EndChargeAnim;
    }

    private string? CurrentAnimation()
    {
        if (!IsValid)
            return null;

        using var state = _node.Visuals.SpineBody?.TryGetAnimationState();
        return state?.GetCurrentAnimationName();
    }

    private GodotObject? FindBone(string name)
    {
        var bone = _skeleton?.FindBone(name);
        if (bone == null)
            return null;

        _bindings.Add(bone);
        return bone.BoundObject;
    }

    private void Dispose()
    {
        BeastFailDiagDisarm();
        if (_hooked)
            return;

        foreach (var binding in _bindings)
            binding.Dispose();

        _bindings.Clear();
    }

    private static float MinXInBand(Vector2 p, Vector2 q, float top, float bottom)
    {
        var lo = Mathf.Min(p.Y, q.Y);
        var hi = Mathf.Max(p.Y, q.Y);
        if (hi < top || lo > bottom)
            return float.MaxValue;

        if (Mathf.IsEqualApprox(p.Y, q.Y))
            return Mathf.Min(p.X, q.X);

        var y0 = Mathf.Max(lo, top);
        var y1 = Mathf.Min(hi, bottom);
        var x0 = Mathf.Lerp(p.X, q.X, (y0 - p.Y) / (q.Y - p.Y));
        var x1 = Mathf.Lerp(p.X, q.X, (y1 - p.Y) / (q.Y - p.Y));
        return Mathf.Min(x0, x1);
    }

    /// <summary>三角形对轴对齐矩形的分离轴测试：两条坐标轴加三条边的法线。</summary>
    private static bool TriangleOverlapsRect(Vector2 a, Vector2 b, Vector2 c, Rect2 rect)
    {
        if (Mathf.Max(a.X, Mathf.Max(b.X, c.X)) < rect.Position.X
            || Mathf.Min(a.X, Mathf.Min(b.X, c.X)) > rect.End.X
            || Mathf.Max(a.Y, Mathf.Max(b.Y, c.Y)) < rect.Position.Y
            || Mathf.Min(a.Y, Mathf.Min(b.Y, c.Y)) > rect.End.Y)
            return false;

        return !SeparatedByEdge(a, b, c, rect) && !SeparatedByEdge(b, c, a, rect) && !SeparatedByEdge(c, a, b, rect);
    }

    private static bool SeparatedByEdge(Vector2 p, Vector2 q, Vector2 other, Rect2 rect)
    {
        var n = new Vector2(q.Y - p.Y, p.X - q.X);
        if (n.LengthSquared() < 1e-6f)
            return false;

        var triSide = n.Dot(other - p);
        var r0 = n.Dot(rect.Position - p);
        var r1 = n.Dot(new Vector2(rect.End.X, rect.Position.Y) - p);
        var r2 = n.Dot(rect.End - p);
        var r3 = n.Dot(new Vector2(rect.Position.X, rect.End.Y) - p);
        var rMin = Mathf.Min(Mathf.Min(r0, r1), Mathf.Min(r2, r3));
        var rMax = Mathf.Max(Mathf.Max(r0, r1), Mathf.Max(r2, r3));
        return triSide >= 0f ? rMax < 0f : rMin > 0f;
    }

    /// <summary>控制台 <c>hb</c> 开着（或常量开着）时，把判定形状画在鹿和暗幕上面；关掉就收走。</summary>
    private void RedrawDebug()
    {
        if (!DebugDrawHitShape && !DanmakuHitboxDebug.IsEnabled)
        {
            FreeDebug();
            return;
        }

        if (_debug == null || !GodotObject.IsInstanceValid(_debug))
        {
            var room = NCombatRoom.Instance;
            if (room == null)
                return;

            _debug = new Node2D { Name = "PlowHitShapeDebug", TopLevel = true, ZAsRelative = false, ZIndex = 4000 };
            _debug.Draw += DrawDebug;
            room.AddChildSafely(_debug);
        }

        _debug.QueueRedraw();
    }

    private void DrawDebug()
    {
        if (_debug == null || !_shapeValid)
            return;

        if (!UsesSkeletonShape)
        {
            _debug.DrawRect(_bounds, DebugFill, filled: true);
            _debug.DrawRect(_bounds, DebugBounds, filled: false, width: 2f);
            return;
        }

        // 一万多个小三角形一次提交；半透明洋红叠在浅色的鹿上看得清。
        if (_debugColors == null || _debugColors.Length != _verts.Length)
        {
            _debugColors = new Color[_verts.Length];
            Array.Fill(_debugColors, DebugFill);
        }

        RenderingServer.CanvasItemAddTriangleArray(_debug.GetCanvasItem(), DanmakuCeremonialBeastHitShape.Triangles, _verts, _debugColors);
        _debug.DrawRect(_bounds, DebugBounds, filled: false, width: 1.5f);
    }

    private void FreeDebug()
    {
        if (_debug != null && GodotObject.IsInstanceValid(_debug))
            _debug.QueueFree();

        _debug = null;
    }
}