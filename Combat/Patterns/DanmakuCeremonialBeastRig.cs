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

    /// <summary>进招之前的世界坐标。结束时真身放回这里，不留在橙框里的站位。</summary>
    private readonly Vector2 _anchorGlobal;

    /// <summary>这一招的开场站位。<c>Place(0, 0)</c> 回到这里。d=3 会把它挪进橙框。</summary>
    private Vector2 _homeGlobal;

    private readonly int _homeZ;

    private readonly bool _homeZRelative;

    private readonly bool _homeTopLevel;

    private readonly bool _homeYSort;

    private readonly Color _homeModulate;

    /// <summary>Phantom rest opacity multiplier on home modulate alpha. Real body stays 1.</summary>
    private float _ghostAlpha = 1f;

    private float _flashModulateWeight;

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

    private readonly Callable _aboveBoxCallable;

    private readonly bool _phantom;

    private readonly Vector2 _homeScale;

    /// <summary>分身自己的骨架。只在构造时取一次，之后不要再 <c>get_skeleton</c>。</summary>
    private GodotObject? _phantomSkeleton;

    private GodotObject? _phantomAnimState;

    private int _aboveBoxDraws;

    /// <summary>咆哮把鹿一直钉在框上面。失败收步不走这条，画前钩子不会因为帧数用完就卸掉。</summary>
    private bool _sustainAbove;

    /// <summary>Cry moved the sprite onto the combat room. Plow never sets this.</summary>
    private bool _mountedBeside;

    private bool _spriteAdopted;

    private Node? _spriteHome;

    private int _spriteHomeIndex = -1;

    private Node? _mountHome;

    private int _mountHomeIndex = -1;

    /// <summary>RemoveChild clears Owner when it is no longer an ancestor. Put it back on unmount so %Visuals still resolves.</summary>
    private Node? _mountOwner;

    private bool _mountUnique;

    /// <summary>身体探进框内底时的蓝雾。和白雾共用材质，离开或 <see cref="ClearFog"/> 时关掉。</summary>
    private bool _boxFog;

    private bool _aboveBoxHooked;

    private ShaderMaterial? _fogMaterial;

    private float _fogAlpha = -1f;

    private static Shader? _sharedFogShader;

    /// <summary>id=61 d=0 蓝雾：<c>rgb(0, 0x49, 0x99)</c>，浓度 0.8。</summary>
    private static readonly Color BoxFogBlue = new(0f, 0x49 / 255f, 0x99 / 255f, 1f);

    private const float BoxFogAlpha = 0.8f;

    /// <summary>开框前抬好的那一只。pattern 接走之后这里清空，避免回合结束再复原一次。</summary>
    private static DanmakuCeremonialBeastRig? _pending;

    private static Creature? _pendingCreature;

    private DanmakuCeremonialBeastRig? _companion;

    private bool _restored;

    private readonly Dictionary<ulong, FogHome> _fogHomes = new();

    /// <summary>第一次改层级前记下的 z / 相对层级 / 是否画在父节点后面，结束时原样放回。</summary>
    private readonly Dictionary<ulong, LayerHome> _layerHomes = new();

    private Node? _spineNode;

    private float _x;

    private float _y;

    private Rect2 _bounds;

    private bool _shapeValid;

    private Node2D? _debug;

    private DanmakuCeremonialBeastRig(
        NCreature node,
        Creature creature,
        Node2D body,
        bool isBeast,
        Rect2 fallbackRect,
        bool phantom = false)
    {
        _node = node;
        _creature = creature;
        _body = body;
        _isBeast = isBeast;
        _phantom = phantom;
        _anchorGlobal = body.GlobalPosition;
        _homeGlobal = _anchorGlobal;
        _homeZ = body.ZIndex;
        _homeZRelative = body.ZAsRelative;
        _homeTopLevel = body.TopLevel;
        _homeYSort = body.YSortEnabled;
        _homeScale = body.Scale;
        _homeModulate = body.Modulate;
        _fallbackRect = fallbackRect;
        _constraints = [];
        _shapeBones = [];
        _boneMatrix = [];
        _srcVerts = [];
        _verts = [];
        _rootBone = null;
        _neutralizeCallable = Callable.From<GodotObject>(OnBeforeWorldTransforms);
        _liftReapplyCallable = Callable.From(ReapplyLift);
        _aboveBoxCallable = Callable.From(OnAboveBoxPreDraw);
        if (phantom)
        {
            var captured = CapturePhantomBones(body);
            _phantomSkeleton = captured.Skeleton;
            _rootBone = captured.Root;
            _constraints = captured.Constraints;
            _shapeBones = captured.ShapeBones;
            _boneMatrix = captured.Matrix;
            _srcVerts = captured.Sources;
            _verts = captured.Verts;
            return;
        }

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

    /// <summary>立绘的屏幕包围盒。节点还没量出来时返回 false，调用方再退回 <see cref="Bounds"/>。</summary>
    internal bool TryVisualGlobalRect(out Rect2 rect)
    {
        rect = default;
        if (!IsValid)
            return false;

        try
        {
            var bounds = _node.Visuals.Bounds;
            if (bounds == null || !GodotObject.IsInstanceValid(bounds))
                return false;

            rect = bounds.GetGlobalRect();
            return rect.Size.X >= 1f && rect.Size.Y >= 1f;
        }
        catch (Exception)
        {
            return false;
        }
    }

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
    /// 战斗框出现之前就把鹿抬到框上。
    /// <see cref="DanmakuPhase"/> 的出场动画会先把不透明内底画出来，pattern 里再 <see cref="Lift"/> 就晚了一截。
    /// </summary>
    internal static void Prelift(MonsterModel enemy, int zIndex, bool sustainAbove = false)
    {
        if (_pending != null)
        {
            if (_pendingCreature == enemy.Creature && _pending.IsValid)
            {
                _pending.Lift(zIndex);
                if (sustainAbove)
                    _pending.SustainAboveBox();
                return;
            }

            DiscardPending();
        }

        var rig = TryCreate(enemy);
        if (rig == null)
            return;

        rig.Lift(zIndex);
        if (sustainAbove)
            rig.SustainAboveBox();
        _pending = rig;
        _pendingCreature = enemy.Creature;
    }

    /// <summary>接走开场前抬好的那一只。对不上就复原，再按现在的怪重做。</summary>
    internal static DanmakuCeremonialBeastRig? AdoptOrCreate(MonsterModel enemy)
    {
        if (_pending == null)
            return TryCreate(enemy);

        var pending = _pending;
        var creature = _pendingCreature;
        _pending = null;
        _pendingCreature = null;
        if (creature == enemy.Creature && pending.IsValid)
            return pending;

        pending.Restore();
        return TryCreate(enemy);
    }

    /// <summary>pattern 没接走时复原。已经接走的是空操作。</summary>
    internal static void DiscardPending()
    {
        var pending = _pending;
        _pending = null;
        _pendingCreature = null;
        pending?.Restore();
    }

    /// <summary>只对开场前那一只做半身和分身。pattern 已经接走时走实例方法。</summary>
    internal static void PrepareHalfPhantom(MonsterModel enemy, Vector2 offsetFrac, float scale, float restFog)
    {
        if (_pending == null || _pendingCreature != enemy.Creature || !_pending.IsValid)
            return;

        _pending.EnsureHalfPhantom(offsetFrac, scale, restFog);
    }

    /// <summary>
    /// 真身缩到 <paramref name="scale"/>，右下方放一个同样大的分身。
    /// 偏移按缩完之后的包围盒算。最后坐进橙框由 <see cref="SeatPairInside"/> 再量一次。
    /// 网格还没出来时先不缩、也不放，下一轮再量。
    /// </summary>
    internal DanmakuCeremonialBeastRig? EnsureHalfPhantom(Vector2 offsetFrac, float scale, float restFog)
    {
        if (_phantom || !IsValid)
            return null;

        if (_companion != null && _companion.IsValid)
        {
            SetVisualScale(scale);
            _companion.SetVisualScale(scale);
            _companion.SetFogAlpha(restFog);
            _companion.AttachPhantomLook();
            if (_lifted)
                _companion.Lift(_liftZ);
            return _companion;
        }

        SetVisualScale(scale);
        UpdateShape();
        var measured = _bounds.Size;
        if (measured.X < 8f || measured.Y < 8f)
        {
            SetVisualScale(1f);
            DanmakuCeremonialBeastPlowPattern.Log($"phantom wait: bounds not ready");
            return null;
        }

        var offset = new Vector2(measured.X * offsetFrac.X, measured.Y * offsetFrac.Y);
        _companion = SpawnPhantom(offset);
        if (_companion == null)
            return null;

        _companion.SetVisualScale(scale);
        _companion.SetFogAlpha(restFog);
        _companion.AttachPhantomLook();
        if (_lifted)
            _companion.Lift(_liftZ);
        return _companion;
    }

    /// <summary>复制身体。不要脚本、信号和分组，骨架另起一份，免得和真身抢同一套槽。</summary>
    internal DanmakuCeremonialBeastRig? SpawnPhantom(Vector2 worldOffset)
    {
        if (!IsValid || _phantom)
            return null;

        var parent = _body.GetParent();
        if (parent == null || !GodotObject.IsInstanceValid(parent))
            return null;

        if (_body.Duplicate((int)Node.DuplicateFlags.UseInstantiation) is not Node2D copy)
        {
            DanmakuCeremonialBeastPlowPattern.Log($"phantom duplicate failed");
            return null;
        }

        try
        {
            copy.Name = "PlowPhantom";
            parent.AddChildSafely(copy);
            StripChrome(copy);
            StripCopiedMaterials(copy, 0);
            if (FindSpineSprite(copy, 0) is { } spine)
                ReseatSpineSkeleton(spine);
            QuietDrivers(copy, 0);
            copy.GlobalRotation = _body.GlobalRotation;
            // 用开场比例，不要用已经缩过的 Scale，否则重试时会再乘一次 0.5。
            copy.Scale = _homeScale;
            // 不要把真身 intro 闪白 bake 进假身 home modulate。
            copy.Modulate = _homeModulate;
            copy.GlobalPosition = _homeGlobal + worldOffset;

            var rig = new DanmakuCeremonialBeastRig(_node, _creature, copy, true, _fallbackRect, phantom: true);
            rig.Hook();
            rig.PlayPhantomIdle();
            rig.UpdateShape();
            var found = rig._shapeBones.Count(b => b != null);
            DanmakuCeremonialBeastPlowPattern.Log(
                $"phantom hook={rig._hooked} root={rig._rootBone != null} constraints={rig._constraints.Length} shapeBones={found}/{rig._shapeBones.Length} offset=({worldOffset.X:0.0},{worldOffset.Y:0.0})");
            return rig;
        }
        catch (Exception ex)
        {
            DanmakuCeremonialBeastPlowPattern.Log($"phantom spawn ex {ex.GetType().Name}");
            if (GodotObject.IsInstanceValid(copy))
                copy.QueueFree();
            return null;
        }
    }

    /// <summary>相对开场比例。1 是原大小。<c>d=0</c>/<c>d=1</c>/<c>d=2</c>不调这个。</summary>
    internal void SetVisualScale(float factor)
    {
        if (!IsValid)
            return;

        _body.Scale = _homeScale * factor;
    }

    /// <summary>
    /// 白色雾。<paramref name="alpha"/> 为 0 时卸掉材质，真身闪完回到原色。
    /// 近似 DR <c>gpu_set_fog</c> 后再加一遍：<c>mix</c> 进白，再加 <c>fog * a</c>。
    /// </summary>
    internal void SetFogAlpha(float alpha)
    {
        if (!IsValid)
            return;

        alpha = Mathf.Clamp(alpha, 0f, 1f);
        if (alpha <= 0.0008f)
        {
            if (_fogAlpha > 0f || _fogMaterial != null)
                ClearFog();
            return;
        }

        var created = _fogMaterial == null || !GodotObject.IsInstanceValid(_fogMaterial);
        if (created)
            _fogMaterial = new ShaderMaterial { Shader = SharedFogShader() };

        if (created || _fogHomes.Count == 0)
            PaintFog();

        if (!created && _fogHomes.Count > 0 && Mathf.Abs(_fogAlpha - alpha) < 0.0008f && !_boxFog)
            return;

        // 白雾路径。蓝雾若还挂着，这里改回白色，避免闪白吃到上一拍的蓝色。
        _boxFog = false;
        _fogMaterial?.SetShaderParameter("fog_color", Colors.White);
        _fogMaterial?.SetShaderParameter("fog_alpha", alpha);
        _fogAlpha = alpha;
    }

    /// <summary>
    /// id=61 d=0 的框内蓝雾：身体和内底相交时叠上，离开就卸。
    /// 颜色 <c>(0, 0x49, 0x99)</c>，浓度 0.8，公式和白雾相同（mix 再加一遍）。
    /// 钉层不会摘材质；Spine 若把网格材质清掉，绘制前会再挂一次。
    /// </summary>
    internal void SetBoxFog(bool inside)
    {
        if (!IsValid)
            return;

        if (!inside)
        {
            if (!_boxFog)
                return;

            ClearFog();
            return;
        }

        var created = _fogMaterial == null || !GodotObject.IsInstanceValid(_fogMaterial);
        if (created)
            _fogMaterial = new ShaderMaterial { Shader = SharedFogShader() };

        _boxFog = true;
        _fogAlpha = BoxFogAlpha;
        _fogMaterial?.SetShaderParameter("fog_color", BoxFogBlue);
        _fogMaterial?.SetShaderParameter("fog_alpha", BoxFogAlpha);
        PaintFog();
    }

    /// <summary>冲撞被另一只的碰撞打断时回到待机。不播 <c>plow_end</c>，那会打开失败收步的钉层。</summary>
    internal void PlayStand()
    {
        _guardRootScale = false;
        _catchUpPose = false;
        if (!IsValid || !_isBeast)
            return;

        if (_phantom)
        {
            PlayPhantomIdle();
            return;
        }

        var state = HoldAnimState();
        if (state == null)
            return;

        foreach (var name in new[] { "idle_loop", "idle", "Idle" })
        {
            try
            {
                var entry = state.Callv("set_animation", [name, true, 0]);
                if (entry.VariantType == Variant.Type.Object && entry.AsGodotObject() != null)
                    return;
            }
            catch (Exception)
            {
                // 换下一个待机名。
            }
        }
    }

    /// <summary>
    /// 抬到战斗框和暗幕上面画（绝对层级）。平时只抬身体，网格靠继承。
    /// 失败收步再把 Spine 精灵和网格钉成绝对层级。这是已有行为，不是这次确认过的原因。
    /// 开场那一帧若网格还停在绝对 z=0，会先被不透明框底盖住，这里在绘制前再钉一次仍低于框的网格。
    /// 子节点最高只到抬层 +1，斩痕在 <c>BeastZ+2</c> 以上，不会被盖住。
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
        HoldMeshesAboveBox();
        ArmAboveBoxDraws(2);
        BeastFailDiag("lift");
    }

    /// <summary>
    /// 每帧都把身体和网格钉在框上面。Spine 会把网格的 <c>ShowBehindParent</c> 清回去，
    /// 只钉开头两帧的话，不透明内底会重新盖住鹿。
    /// </summary>
    internal void SustainAboveBox()
    {
        if (!IsValid || !_lifted)
            return;

        _sustainAbove = true;
        PinBody();
        HoldMeshesAboveBox();
        MountBesideArena();
        if (!_aboveBoxHooked)
            ArmAboveBoxDraws(8);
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

    /// <summary>闪白：0 原色，1 接近纯白。假身半透明时仍保留 ghost alpha。</summary>
    internal void SetFlash(float weight)
    {
        if (!IsValid)
            return;

        _flashModulateWeight = Mathf.Clamp(weight, 0f, 1f);
        ApplyBodyModulate();
    }

    /// <summary>
    /// 假身半透明：乘在原 modulate 的 alpha 上。真身保持 1。
    /// 叠层（fog / 白三角 flash）应关掉，只用这个表现半透明鹿影。
    /// </summary>
    internal void SetGhostAlpha(float alpha)
    {
        if (!IsValid)
            return;

        _ghostAlpha = Mathf.Clamp(alpha, 0f, 1f);
        ApplyBodyModulate();
    }

    private void ApplyBodyModulate()
    {
        if (!IsValid)
            return;

        var lit = _homeModulate.Lerp(new Color(2.6f, 2.6f, 2.6f, _homeModulate.A), _flashModulateWeight);
        _body.Modulate = new Color(lit.R, lit.G, lit.B, _homeModulate.A * _ghostAlpha);
    }

    internal void PlayCharge()
    {
        // 下一撞开始：不再补刷 plow_end。网格若已钉成绝对层级，就留到 Restore，避免中途放回 z=0 再闪一次。
        _guardRootScale = false;
        _catchUpPose = false;
        // 冲撞和橙魂 CG 不再挂绘制前探针，也不在清根位移的回调里读动画状态。
        BeastFailDiagWatch(false);
        if (!IsValid)
        {
            BeastFailDiag("PlayCharge");
            return;
        }

        if (_phantom)
            PlayRawAnim(loop: true, ChargeAnim, "Plow");
        else
            _node.SetAnimationTrigger(_isBeast ? ChargeTrigger : GenericHurtTrigger);
        BeastFailDiag("PlayCharge");
    }

    /// <summary>原版受伤：仪式兽是 <c>PlowHit</c>（任意状态进 <c>hurt</c>，播完回 <c>idle_loop</c>）。</summary>
    internal void PlayHurt()
    {
        _guardRootScale = false;
        _catchUpPose = false;
        BeastFailDiagWatch(false);
        if (!IsValid)
        {
            BeastFailDiag("PlayHurt");
            return;
        }

        if (_phantom)
            PlayRawAnim(loop: false, "hurt", "Hit", "hit", "plow_hit", BeastHurtTrigger);
        else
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
        if (_phantom)
            PlayRawAnim(loop: false, EndChargeAnim, EndChargeTrigger);
        else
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
            // 没缩过时比例是 1，d=0/1/2 的包围盒和原来一样。d=3 的 0.5 要跟着缩小。
            var factor = ScaleFactor();
            var origin = _homeGlobal + new Vector2(_x, _y);
            var pos = origin + new Vector2(_fallbackRect.Position.X * factor.X, _fallbackRect.Position.Y * factor.Y);
            var size = new Vector2(_fallbackRect.Size.X * factor.X, _fallbackRect.Size.Y * factor.Y);
            var r = new Rect2(pos, size);
            _bounds = r;
            _shapeValid = true;
            RedrawDebug();
            SyncPresentation();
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
        SyncPresentation();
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

        if (_phantom)
        {
            PhantomAnimState()?.Set("time_scale", scale);
            return;
        }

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
        if (_restored)
            return;

        _restored = true;
        FreePhantomPresentation();
        if (_companion != null)
        {
            var companion = _companion;
            _companion = null;
            companion.Restore();
        }

        BeastFailDiag("restore");
        BeastFailDiagDisarm();
        FreeDebug();
        var lifted = _lifted;
        _lifted = false;
        _guardRootScale = false;
        _catchUpPose = false;
        ClearFog();
        ReleaseLift();
        if (_phantom)
        {
            if (_hooked)
                Unhook();
            else
                Dispose();
            if (GodotObject.IsInstanceValid(_body))
                _body.QueueFree();
            return;
        }

        if (!IsValid)
        {
            ReleaseAdoptedSprite();
            Unhook();
            Dispose();
            return;
        }

        _x = 0f;
        _y = 0f;
        _homeGlobal = _anchorGlobal;
        _body.GlobalPosition = _anchorGlobal;
        _body.Scale = _homeScale;
        _ghostAlpha = 1f;
        _flashModulateWeight = 0f;
        _body.Modulate = _homeModulate;
        if (lifted)
        {
            _body.ZIndex = _homeZ;
            _body.ZAsRelative = _homeZRelative;
        }

        // Sprite follows the body home first, then goes back to its old parent at that pose.
        ReleaseAdoptedSprite();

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
        if (!UsesSkeletonShape)
            return;

        if (_phantom)
        {
            if (SpineSpriteNode() is not Node sprite)
                return;

            var err = sprite.Connect("before_world_transforms_change", _neutralizeCallable);
            _hooked = err == Error.Ok;
            return;
        }

        if (_node.Visuals.SpineBody is not { } mega)
            return;

        _hooked = mega.ConnectBeforeWorldTransformsChange(_neutralizeCallable) == Error.Ok;
    }

    private void Unhook()
    {
        if (!_hooked)
            return;

        _hooked = false;
        _unhookWhenSettled = false;
        if (_phantom)
        {
            if (SpineSpriteNode() is Node phantomSpine
                && phantomSpine.IsConnected("before_world_transforms_change", _neutralizeCallable))
                phantomSpine.Disconnect("before_world_transforms_change", _neutralizeCallable);
        }
        else if (IsValid && _node.Visuals.SpineBody is { } sprite)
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
        if (_phantom)
        {
            var node = SpineSpriteNode();
            return node != null && GodotObject.IsInstanceValid(node) ? node : null;
        }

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

    /// <summary>
    /// The orange box is a direct child of the combat room (z 0). Cry's close-up hides that box
    /// instead of lifting it over the dim.
    /// The deer sprite starts under SceneContainer (z -10). Absolute z there does not paint over the box
    /// when an ancestor canvas group, clip, or viewport flattens the subtree. Reparenting without
    /// <c>TopLevel</c> still left the art under that flatten (PR#31, z 3012).
    /// Cry (<see cref="_sustainAbove"/> only) puts the drawable on the room, just after the arena, and
    /// sets <c>TopLevel</c> so it sorts on the same canvas as the dim and the close-up prompt.
    /// Sort key is <see cref="DanmakuCeremonialBeastCryPattern.BeastDrawZ"/> (3012). Prompt stays at 3024.
    /// Spine slot meshes set <c>ShowBehindParent</c> every skeleton update; each pre-draw clears that
    /// and pins them to the same absolute z, otherwise the pixels stay in the old parent.
    /// </summary>
    private void MountBesideArena()
    {
        if (!_sustainAbove || _phantom || !IsValid)
            return;

        AdoptSpriteUnderBody();

        var arena = DanmakuArenaHost.Arena;
        var room = arena != null && GodotObject.IsInstanceValid(arena.Node) ? arena.Node.GetParent() : null;
        if (room != null && GodotObject.IsInstanceValid(room) && arena != null)
        {
            try
            {
                if (_body.GetParent() != room)
                {
                    var home = _body.GetParent();
                    if (!_mountedBeside)
                    {
                        if (home != null && GodotObject.IsInstanceValid(home))
                        {
                            _mountHome = home;
                            _mountHomeIndex = _body.GetIndex();
                            _mountOwner = _body.Owner;
                            _mountUnique = _body.UniqueNameInOwner;
                            _mountedBeside = true;
                        }
                    }

                    if (_mountedBeside)
                    {
                        var xf = _body.IsInsideTree() ? _body.GlobalTransform : _body.Transform;
                        if (home != null && GodotObject.IsInstanceValid(home) && home != room)
                            home.RemoveChild(_body);
                        if (_body.GetParent() != room)
                            room.AddChild(_body);
                        if (_body.IsInsideTree())
                            _body.GlobalTransform = xf;
                    }
                }

                SeatAfterArena(room, arena.Node);
            }
            catch (Exception)
            {
                // A failed reparent must not abort the turn. TopLevel below still runs in place.
            }
        }

        RaiseDrawAnchor();
        PinSlotMeshes(_body, 0);
        if (IsValid && _body.IsInsideTree())
            _body.GlobalPosition = _homeGlobal + new Vector2(_x, _y);
    }

    /// <summary>
    /// <see cref="NCreature.Body"/> is not always the SpineSprite. Slot meshes that stay under
    /// SceneContainer keep drawing under the box no matter what z the body node uses.
    /// Pull the sprite under the body once so place, reparent, and TopLevel move the pixels.
    /// </summary>
    private void AdoptSpriteUnderBody()
    {
        if (_spriteAdopted || _phantom || !IsValid)
            return;

        var sprite = SpineSpriteNode();
        if (sprite == null || sprite == _body || IsDescendant(_body, sprite))
            return;

        var home = sprite.GetParent();
        if (home == null || !GodotObject.IsInstanceValid(home))
            return;

        try
        {
            var index = sprite.GetIndex();
            var hasXf = sprite is Node2D && sprite.IsInsideTree();
            var xf = hasXf ? ((Node2D)sprite).GlobalTransform : default;
            home.RemoveChild(sprite);
            _body.AddChild(sprite);
            if (hasXf && sprite is Node2D placed && placed.IsInsideTree())
                placed.GlobalTransform = xf;
            if (sprite is Node2D adopted)
            {
                if (adopted.TopLevel)
                    adopted.TopLevel = false;
                if (adopted.ShowBehindParent)
                    adopted.ShowBehindParent = false;
            }

            _spriteHome = home;
            _spriteHomeIndex = index;
            _spriteAdopted = true;
        }
        catch (Exception)
        {
            // The body TopLevel path still runs when the sprite cannot move.
        }
    }

    /// <summary>
    /// Same trick as <see cref="DanmakuScreenDim"/> and the Z prompt: TopLevel plus an absolute z
    /// on the combat-room canvas. That is what actually draws above the arena control.
    /// </summary>
    private void RaiseDrawAnchor()
    {
        if (!GodotObject.IsInstanceValid(_body))
            return;

        var inTree = _body.IsInsideTree();
        var xf = inTree ? _body.GlobalTransform : _body.Transform;
        if (!_body.TopLevel)
        {
            _body.TopLevel = true;
            if (inTree)
                _body.GlobalTransform = xf;
        }

        if (_body.YSortEnabled)
            _body.YSortEnabled = false;
        if (_body.ShowBehindParent)
            _body.ShowBehindParent = false;
        if (_body.ClipChildren != CanvasItem.ClipChildrenMode.Disabled)
            _body.ClipChildren = CanvasItem.ClipChildrenMode.Disabled;
        if (_body.ZAsRelative)
            _body.ZAsRelative = false;
        if (_body.ZIndex != _liftZ)
            _body.ZIndex = _liftZ;
    }

    private void ReleaseAdoptedSprite()
    {
        if (!_spriteAdopted)
            return;

        _spriteAdopted = false;
        var sprite = _spineNode;
        var home = _spriteHome;
        var index = _spriteHomeIndex;
        _spriteHome = null;
        _spriteHomeIndex = -1;
        if (sprite == null || home == null || !GodotObject.IsInstanceValid(sprite) || !GodotObject.IsInstanceValid(home))
            return;
        if (sprite.GetParent() == home)
            return;

        try
        {
            var hasXf = sprite is Node2D && sprite.IsInsideTree();
            var xf = hasXf ? ((Node2D)sprite).GlobalTransform : default;
            var parent = sprite.GetParent();
            if (parent != null && GodotObject.IsInstanceValid(parent))
                parent.RemoveChild(sprite);
            if (sprite.GetParent() != home)
                home.AddChild(sprite);
            if (hasXf && sprite is Node2D placed && placed.IsInsideTree())
                placed.GlobalTransform = xf;
            if (index >= 0 && index < home.GetChildCount() && sprite.GetIndex() != index)
                home.MoveChild(sprite, index);
        }
        catch (Exception)
        {
            // The body restore still puts the rig back if the sprite parent cannot be restored.
        }
    }

    private void ReleaseTopLevel()
    {
        if (!GodotObject.IsInstanceValid(_body))
            return;

        if (_body.YSortEnabled != _homeYSort)
            _body.YSortEnabled = _homeYSort;
        if (_body.TopLevel == _homeTopLevel)
            return;

        var inTree = _body.IsInsideTree();
        var xf = inTree ? _body.GlobalTransform : _body.Transform;
        _body.TopLevel = _homeTopLevel;
        if (inTree)
            _body.GlobalTransform = xf;
    }

    /// <summary>
    /// <c>move_child</c> inserts at the given index after removal and does not shift that index down,
    /// so only move the sprite backward. If it is still before the arena, append it first.
    /// </summary>
    private void SeatAfterArena(Node room, Node arena)
    {
        if (_body.GetParent() != room || arena.GetParent() != room)
            return;

        if (_body.GetIndex() < arena.GetIndex())
        {
            var xf = _body.GlobalTransform;
            room.RemoveChild(_body);
            room.AddChild(_body);
            _body.GlobalTransform = xf;
        }

        var target = arena.GetIndex() + 1;
        if (_body.GetIndex() != target && target >= 0 && target < room.GetChildCount())
            room.MoveChild(_body, target);
    }

    private void PinSlotMeshes(Node node, int depth)
    {
        if (depth > 8 || !GodotObject.IsInstanceValid(node))
            return;

        foreach (var child in node.GetChildren())
        {
            if (!GodotObject.IsInstanceValid(child))
                continue;

            if (child is CanvasItem canvas && child != _body)
            {
                // sort_slot_nodes turns ShowBehindParent back on for every child. That flag draws the
                // art behind the lifted node, into the flattened scene container, under the box.
                if (IsSlotMesh(child) || IsSpineSpriteNode(child))
                    PinMeshAtLift(canvas);
                else
                    ClearBehindOnly(canvas);
            }
            PinSlotMeshes(child, depth + 1);
        }
    }

    private static bool IsSlotMesh(Node node)
    {
        try
        {
            var cls = node.GetClass();
            return cls is "SpineMesh2D" or "MeshInstance2D"
                || node.IsClass("SpineMesh2D")
                || node.IsClass("MeshInstance2D");
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool IsSpineSpriteNode(Node node)
    {
        try
        {
            return node.GetClass() == "SpineSprite" || node.IsClass("SpineSprite");
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Drop <c>ShowBehindParent</c> without changing z. The home is restored with the meshes.</summary>
    private void ClearBehindOnly(CanvasItem item)
    {
        if (!GodotObject.IsInstanceValid(item) || !item.ShowBehindParent)
            return;

        var id = item.GetInstanceId();
        if (!_layerHomes.ContainsKey(id))
        {
            _layerHomes[id] = new LayerHome
            {
                Z = item.ZIndex,
                Relative = item.ZAsRelative,
                Behind = true,
            };
        }

        item.ShowBehindParent = false;
    }

    /// <summary>
    /// Same absolute z on every slot mesh so tree order stays the draw order.
    /// Homes go through <see cref="_layerHomes"/> and <see cref="ReleaseLift"/> puts them back.
    /// </summary>
    private void PinMeshAtLift(CanvasItem item)
    {
        if (!GodotObject.IsInstanceValid(item) || item == _body)
            return;

        var id = item.GetInstanceId();
        if (!_layerHomes.ContainsKey(id))
        {
            _layerHomes[id] = new LayerHome
            {
                Z = item.ZIndex,
                Relative = item.ZAsRelative,
                Behind = item.ShowBehindParent,
            };
        }

        if (item.ShowBehindParent)
            item.ShowBehindParent = false;
        if (item.ZAsRelative)
            item.ZAsRelative = false;
        if (item.ZIndex != _liftZ)
            item.ZIndex = _liftZ;
    }

    private void UnmountBesideArena()
    {
        if (!_mountedBeside)
            return;

        _mountedBeside = false;
        var index = _mountHomeIndex;
        _mountHomeIndex = -1;
        if (!GodotObject.IsInstanceValid(_body))
        {
            _mountHome = null;
            return;
        }

        var home = _mountHome;
        _mountHome = null;
        if (home == null || !GodotObject.IsInstanceValid(home))
        {
            if (GodotObject.IsInstanceValid(_node) && GodotObject.IsInstanceValid(_node.Visuals))
                home = _node.Visuals;
        }

        if (home == null || !GodotObject.IsInstanceValid(home))
            return;

        try
        {
            if (_body.GetParent() != home)
            {
                var xf = _body.IsInsideTree() ? _body.GlobalTransform : _body.Transform;
                var parent = _body.GetParent();
                if (parent != null && parent != home && GodotObject.IsInstanceValid(parent))
                    parent.RemoveChild(_body);
                if (_body.GetParent() != home)
                    home.AddChild(_body);
                _body.GlobalTransform = xf;
                if (index >= 0 && index < home.GetChildCount() && _body.GetIndex() != index)
                    home.MoveChild(_body, index);
            }
        }
        catch (Exception)
        {
            // Restore still writes scale, position, and z on whatever parent kept the sprite.
        }

        if (GodotObject.IsInstanceValid(_body) && _body.GetParent() == home)
            RestoreMountOwner();
    }

    private void RestoreMountOwner()
    {
        var owner = _mountOwner;
        var unique = _mountUnique;
        _mountOwner = null;
        _mountUnique = false;
        if (!GodotObject.IsInstanceValid(_body) || owner == null || !GodotObject.IsInstanceValid(owner))
            return;
        if (!owner.IsAncestorOf(_body))
            return;

        try
        {
            if (_body.Owner != owner)
                _body.Owner = owner;
            if (unique && !_body.UniqueNameInOwner)
                _body.UniqueNameInOwner = true;
        }
        catch (Exception)
        {
            // The rig keeps its own reference to the sprite if the scene owner cannot be restored.
        }
    }

    private void ReleaseLift()
    {
        ReleaseTopLevel();
        UnmountBesideArena();
        DisarmAboveBox();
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

        var skel = _phantom ? _phantomSkeleton : _skeleton?.BoundObject;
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
        if (_phantom)
            return PhantomAnimState();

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

        var skel = _phantom ? _phantomSkeleton : _skeleton?.BoundObject;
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
        // 分身不能退回真身的 Visuals，否则清位移和取动画状态会打到真身上。
        if (_spineNode == null && !_phantom)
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

    private void HoldMeshesAboveBox()
    {
        if (!_lifted || !IsValid || _guardRootScale)
            return;

        var occ = BoxOcclusionZ();
        var sprite = SpineSpriteNode();
        if (sprite is CanvasItem spriteItem && sprite != _body && !IsDescendant(_body, sprite))
            PinIfAtOrBelow(spriteItem, occ);

        PinIfBelowChildren(_body, occ, 0);
    }

    /// <summary>抬层之后的前几帧绘制前再看一次。失败收步自己钉，这里碰上就卸掉。</summary>
    private void ArmAboveBoxDraws(int frames)
    {
        _aboveBoxDraws = Math.Max(_aboveBoxDraws, frames);
        if (_aboveBoxHooked || frames <= 0)
            return;

        try
        {
            var server = Engine.GetSingleton("RenderingServer");
            if (server == null)
                return;

            var err = server.Connect("frame_pre_draw", _aboveBoxCallable);
            _aboveBoxHooked = err == Error.Ok;
        }
        catch (Exception)
        {
            _aboveBoxHooked = false;
        }
    }

    private void OnAboveBoxPreDraw()
    {
        if (_guardRootScale || !_lifted || !IsValid)
        {
            DisarmAboveBox();
            return;
        }

        HoldMeshesAboveBox();
        if (_sustainAbove)
            MountBesideArena();
        if (_boxFog && _fogMaterial != null && GodotObject.IsInstanceValid(_fogMaterial))
            PaintFog();
        if (_sustainAbove)
            return;

        _aboveBoxDraws--;
        if (_aboveBoxDraws <= 0)
            DisarmAboveBox();
    }

    private void DisarmAboveBox()
    {
        _aboveBoxDraws = 0;
        _sustainAbove = false;
        if (!_aboveBoxHooked)
            return;

        _aboveBoxHooked = false;
        try
        {
            var server = Engine.GetSingleton("RenderingServer");
            if (server != null && server.IsConnected("frame_pre_draw", _aboveBoxCallable))
                server.Disconnect("frame_pre_draw", _aboveBoxCallable);
        }
        catch (Exception)
        {
            // 卸钩失败也不能挡住复原。
        }
    }

    private void PinIfBelowChildren(Node node, int occ, int depth)
    {
        if (depth > 5 || !GodotObject.IsInstanceValid(node))
            return;

        foreach (var child in node.GetChildren())
        {
            if (!GodotObject.IsInstanceValid(child))
                continue;

            if (child is CanvasItem canvas)
                PinIfAtOrBelow(canvas, occ);
            PinIfBelowChildren(child, occ, depth + 1);
        }
    }

    /// <summary>已经继承到身体抬层上的相对子节点不动。只有仍不高于框底的才钉成绝对层级。</summary>
    private void PinIfAtOrBelow(CanvasItem item, int occ)
    {
        if (!GodotObject.IsInstanceValid(item))
            return;

        if (EffectiveZ(item) > occ)
            return;

        PinAboveBox(item);
    }

    private static int BoxOcclusionZ()
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null || !GodotObject.IsInstanceValid(arena.Node))
            return 0;

        var interior = arena.Interior;
        if (interior != null && GodotObject.IsInstanceValid(interior))
            return EffectiveZ(interior);

        return EffectiveZ(arena.Node);
    }

    /// <summary>相对 z 沿 CanvasItem 父链相加，到第一个绝对 z 停止。</summary>
    private static int EffectiveZ(CanvasItem item)
    {
        var z = item.ZIndex;
        if (!item.ZAsRelative)
            return z;

        var guard = 0;
        Node? parent = item.GetParent();
        while (parent != null && guard++ < 16)
        {
            if (parent is CanvasItem canvas)
            {
                z += canvas.ZIndex;
                if (!canvas.ZAsRelative)
                    break;
            }

            parent = parent.GetParent();
        }

        return z;
    }

    private static bool IsDescendant(Node root, Node node)
    {
        var guard = 0;
        for (Node? n = node; n != null && guard++ < 16; n = n.GetParent())
        {
            if (n == root)
                return true;
        }

        return false;
    }

    private Vector2 ScaleFactor()
    {
        if (!GodotObject.IsInstanceValid(_body))
            return Vector2.One;

        var sx = Mathf.Abs(_homeScale.X) < 0.0001f ? 1f : _body.Scale.X / _homeScale.X;
        var sy = Mathf.Abs(_homeScale.Y) < 0.0001f ? 1f : _body.Scale.Y / _homeScale.Y;
        return new Vector2(sx, sy);
    }

    private void ClearFog()
    {
        _boxFog = false;
        // 假身是 Duplicate 出来的，可能还握着真身雾材质的引用。
        // 先全部摘掉雾材质再 Dispose，恢复 home 时也要 IsInstanceValid，否则会抛 ObjectDisposedException 软锁整场战斗。
        foreach (var (id, home) in _fogHomes)
        {
            var obj = GodotObject.InstanceFromId(id);
            if (obj is not CanvasItem item || !GodotObject.IsInstanceValid(item))
                continue;

            if (_fogMaterial != null && item.Material == _fogMaterial)
                item.Material = null;

            var homeMat = home.Material;
            if (homeMat != null && GodotObject.IsInstanceValid(homeMat) && homeMat != _fogMaterial)
                item.Material = homeMat;
            else if (item.Material == _fogMaterial)
                item.Material = null;

            item.UseParentMaterial = home.UseParent;
        }

        _fogHomes.Clear();
        if (_fogMaterial != null)
        {
            if (GodotObject.IsInstanceValid(_fogMaterial))
                _fogMaterial.Dispose();
            _fogMaterial = null;
        }

        _fogAlpha = -1f;
    }

    private void PaintFog()
    {
        if (_fogMaterial == null)
            return;

        var sprite = SpineSpriteNode();
        if (sprite is CanvasItem canvas)
            AssignFog(canvas);
        if (sprite != null)
            PaintFogChildren(sprite, 0);
        else if (_body is CanvasItem body)
            AssignFog(body);
    }

    private void PaintFogChildren(Node node, int depth)
    {
        if (depth > 6 || !GodotObject.IsInstanceValid(node))
            return;

        foreach (var child in node.GetChildren())
        {
            if (!GodotObject.IsInstanceValid(child))
                continue;

            if (child is CanvasItem canvas && IsFogTarget(child))
                AssignFog(canvas);
            PaintFogChildren(child, depth + 1);
        }
    }

    private static bool IsFogTarget(Node node)
    {
        var cls = node.GetClass();
        return cls is "SpineSprite" or "MeshInstance2D" or "Sprite2D"
            || node.IsClass("SpineSprite")
            || node.IsClass("MeshInstance2D");
    }

    private void AssignFog(CanvasItem item)
    {
        if (!GodotObject.IsInstanceValid(item) || _fogMaterial == null)
            return;

        var id = item.GetInstanceId();
        if (!_fogHomes.ContainsKey(id))
        {
            // 不要把已挂上的雾材质记成“原材质”，否则 ClearFog 会把已 Dispose 的雾写回去。
            var current = item.Material;
            if (current == _fogMaterial || (current != null && !GodotObject.IsInstanceValid(current)))
                current = null;

            _fogHomes[id] = new FogHome
            {
                Material = current,
                UseParent = item.UseParentMaterial,
            };
        }

        item.UseParentMaterial = false;
        if (item.Material != _fogMaterial)
            item.Material = _fogMaterial;
    }

    private static Shader SharedFogShader()
    {
        if (_sharedFogShader != null && GodotObject.IsInstanceValid(_sharedFogShader))
            return _sharedFogShader;

        _sharedFogShader = new Shader
        {
            Code = """
                shader_type canvas_item;
                uniform vec4 fog_color : source_color = vec4(1.0);
                uniform float fog_alpha = 0.0;
                void fragment() {
                    vec4 tex = texture(TEXTURE, UV);
                    float a = clamp(fog_alpha, 0.0, 1.0);
                    vec3 fog = fog_color.rgb;
                    vec3 c = mix(tex.rgb, fog, a);
                    c += fog * a;
                    COLOR = vec4(c, tex.a * COLOR.a);
                }
                """,
        };
        return _sharedFogShader;
    }


    private readonly struct PhantomCapture
    {
        internal GodotObject? Skeleton { get; init; }

        internal GodotObject? Root { get; init; }

        internal GodotObject[] Constraints { get; init; }

        internal GodotObject?[] ShapeBones { get; init; }

        internal float[] Matrix { get; init; }

        internal Vector2[] Sources { get; init; }

        internal Vector2[] Verts { get; init; }
    }

    /// <summary>只在构造时取一次骨架。之后再 <c>get_skeleton</c> 会把包装标失效。</summary>
    private static PhantomCapture CapturePhantomBones(Node body)
    {
        var boneNames = DanmakuCeremonialBeastHitShape.Bones;
        var empty = new PhantomCapture
        {
            Constraints = [],
            ShapeBones = new GodotObject?[boneNames.Length],
            Matrix = new float[boneNames.Length * 6],
            Sources = new Vector2[Math.Max(0, DanmakuCeremonialBeastHitShape.VertexStart.Length - 1)],
            Verts = new Vector2[DanmakuCeremonialBeastHitShape.PieceSource.Length],
        };

        var sprite = FindSpineSprite(body, 0);
        if (sprite == null || !sprite.HasMethod("get_skeleton"))
            return empty;

        var skel = sprite.Call("get_skeleton").AsGodotObject();
        if (skel == null || !GodotObject.IsInstanceValid(skel))
            return empty;

        var constraints = new List<GodotObject>();
        if (skel.HasMethod("find_transform_constraint"))
        {
            foreach (var name in RootMotionConstraints)
            {
                var native = skel.Call("find_transform_constraint", name);
                if (native.VariantType == Variant.Type.Object
                    && native.AsGodotObject() is { } constraint
                    && GodotObject.IsInstanceValid(constraint))
                    constraints.Add(constraint);
            }
        }

        var shapeBones = new GodotObject?[boneNames.Length];
        for (var i = 0; i < boneNames.Length; i++)
            shapeBones[i] = RawBone(skel, boneNames[i]);

        return new PhantomCapture
        {
            Skeleton = skel,
            Root = RawBone(skel, RootMotionBone),
            Constraints = constraints.ToArray(),
            ShapeBones = shapeBones,
            Matrix = empty.Matrix,
            Sources = empty.Sources,
            Verts = empty.Verts,
        };
    }

    private static GodotObject? RawBone(GodotObject skel, string name)
    {
        if (!skel.HasMethod("find_bone"))
            return null;

        var native = skel.Call("find_bone", name);
        if (native.VariantType != Variant.Type.Object)
            return null;

        var bone = native.AsGodotObject();
        return bone != null && GodotObject.IsInstanceValid(bone) ? bone : null;
    }

    private static void ReseatSpineSkeleton(Node sprite)
    {
        Variant res = default;
        if (sprite.HasMethod("get_skeleton_data_res"))
            res = sprite.Call("get_skeleton_data_res");
        else
            res = sprite.Get("skeleton_data_res");

        if (res.VariantType != Variant.Type.Object || res.AsGodotObject() == null)
            return;

        if (sprite.HasMethod("set_skeleton_data_res"))
            sprite.Call("set_skeleton_data_res", res);
        else
            sprite.Set("skeleton_data_res", res);
    }

    private static void StripChrome(Node root)
    {
        var doomed = new List<Node>();
        CollectChrome(root, doomed);
        foreach (var node in doomed)
        {
            if (!GodotObject.IsInstanceValid(node))
                continue;

            node.GetParent()?.RemoveChild(node);
            node.Free();
        }
    }

    /// <summary>
    /// Duplicate 会把真身正在用的雾 ShaderMaterial 引用一起拷走。
    /// 假身开场前先摘掉，避免两只共握同一份材质，Restore 时 Dispose 把另一只带崩。
    /// </summary>
    private static void StripCopiedMaterials(Node node, int depth)
    {
        if (depth > 8 || !GodotObject.IsInstanceValid(node))
            return;

        if (node is CanvasItem canvas && IsFogTarget(node))
        {
            canvas.Material = null;
            canvas.UseParentMaterial = true;
        }

        foreach (var child in node.GetChildren())
        {
            if (GodotObject.IsInstanceValid(child))
                StripCopiedMaterials(child, depth + 1);
        }
    }

    private static void CollectChrome(Node node, List<Node> doomed)
    {
        if (!GodotObject.IsInstanceValid(node))
            return;

        foreach (var child in node.GetChildren())
        {
            if (!GodotObject.IsInstanceValid(child))
                continue;

            if (child is Control && FindSpineSprite(child, 0) == null)
            {
                doomed.Add(child);
                continue;
            }

            CollectChrome(child, doomed);
        }
    }

    private static void QuietDrivers(Node node, int depth)
    {
        if (depth > 8 || !GodotObject.IsInstanceValid(node))
            return;

        var cls = node.GetClass();
        if (cls == "AnimationTree" || node.IsClass("AnimationTree"))
        {
            node.Set("active", false);
            node.ProcessMode = Node.ProcessModeEnum.Disabled;
        }
        else if (cls == "AnimationPlayer" || node.IsClass("AnimationPlayer"))
        {
            if (node.HasMethod("stop"))
                node.Call("stop");
            node.ProcessMode = Node.ProcessModeEnum.Disabled;
        }

        foreach (var child in node.GetChildren())
            QuietDrivers(child, depth + 1);
    }

    private GodotObject? PhantomAnimState()
    {
        if (_phantomAnimState != null && GodotObject.IsInstanceValid(_phantomAnimState))
            return _phantomAnimState;

        var sprite = SpineSpriteNode();
        if (sprite == null || !sprite.HasMethod("get_animation_state"))
            return null;

        var state = sprite.Call("get_animation_state").AsGodotObject();
        if (state != null && GodotObject.IsInstanceValid(state))
            _phantomAnimState = state;
        return _phantomAnimState;
    }

    private void PlayRawAnim(bool loop, params string[] names)
    {
        var state = PhantomAnimState();
        if (state == null)
            return;

        foreach (var name in names)
        {
            if (string.IsNullOrEmpty(name))
                continue;

            try
            {
                var entry = state.Callv("set_animation", [name, loop, 0]);
                if (entry.VariantType == Variant.Type.Nil)
                    continue;
                if (entry.VariantType == Variant.Type.Object && entry.AsGodotObject() == null)
                    continue;
                return;
            }
            catch (Exception)
            {
                // 换下一个动画名。
            }
        }
    }

    private void PlayPhantomIdle() => PlayRawAnim(loop: true, "idle_loop", "idle", "Idle");

    private readonly struct FogHome
    {
        internal Material? Material { get; init; }

        internal bool UseParent { get; init; }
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

        if (_phantom)
        {
            var name = HeldAnimName();
            return string.IsNullOrEmpty(name) ? null : name;
        }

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