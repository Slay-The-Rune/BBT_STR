using System.Reflection;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.TestSupport;

namespace BBT_STR.Combat;

/// <summary>
/// 把仪式兽的 Spine 抬到战斗框上面。蓝雾、白闪、冲刺位移都写在这只身上，回合结束送回原位。
/// </summary>
internal sealed class DanmakuCeremonialBeastActor
{
    internal const int BodyZ = 50;

    private static readonly Color FogBlue = new(0f, 0x49 / 255f, 0x99 / 255f, 1f);

    private const int BoneAttempts = 20;

    private readonly Node _visuals;

    private readonly Node? _creature;

    private readonly Node2D _motion;

    private readonly Vector2 _motionHomePosition;

    private readonly Vector2 _bodyHomePosition;

    private readonly int _motionHomeZ;

    private readonly bool _motionHomeZRelative;

    private readonly Vector2 _boundsOffset;

    private readonly Vector2 _boundsSize;

    private ShaderMaterial? _fogMaterial;

    private Material? _savedSpineMaterial;

    private CanvasItem? _fogTarget;

    private Node? _spine;

    private GodotObject? _skeleton;

    private Godot.Collections.Array? _bones;

    private GodotObject? _animState;

    private int _boneAttempts;

    private bool _bonesFetched;

    private Node? _windupLines;

    private ulong _sampleFrame = ulong.MaxValue;

    private DeerSample _sample;

    private readonly List<(AnimationPlayer Player, float Speed)> _players = new();

    private Callable? _deferredPin;

    private SceneTree? _pinTree;

    private bool _owned;

    private bool _hasPose;

    private float _targetX;

    private float _targetY;

    private float _clock = 1f;

    private Vector2 _holdOrigin;

    private int _rootAttempts;

    private GodotObject? _rootBone;

    private bool _loggedMeasure;

    private bool _loopArmed;

    private bool _offsetLocked;

    private int _lockAttempts;

    private Vector2 _lockedOrigin;

    private Vector2 _lockedHead;

    internal float LastMeshX { get; private set; } = float.NaN;

    internal string MeasureNote { get; private set; } = "none";

    private DanmakuCeremonialBeastActor(
        MonsterModel monster,
        Node2D body,
        Node2D motion,
        Node? creature,
        Node visuals,
        Vector2 homeGlobal,
        Vector2 motionHomePosition,
        Vector2 bodyHomePosition,
        Vector2 homeScale,
        float homeRotation,
        Color homeModulate,
        int homeZ,
        bool homeZRelative,
        Vector2 boundsOffset,
        Vector2 boundsSize)
    {
        Monster = monster;
        Body = body;
        _motion = motion;
        _creature = creature;
        _visuals = visuals;
        HomeGlobal = homeGlobal;
        _motionHomePosition = motionHomePosition;
        _bodyHomePosition = bodyHomePosition;
        _motionHomeZ = motion.ZIndex;
        _motionHomeZRelative = motion.ZAsRelative;
        HomeScale = homeScale;
        HomeRotation = homeRotation;
        HomeModulate = homeModulate;
        HomeZ = homeZ;
        HomeZRelative = homeZRelative;
        _boundsOffset = boundsOffset;
        _boundsSize = boundsSize;
    }

    internal MonsterModel Monster { get; }

    internal Node2D Body { get; }

    internal Vector2 HomeGlobal { get; }

    internal Vector2 HomeScale { get; }

    internal float HomeRotation { get; }

    internal Color HomeModulate { get; }

    internal int HomeZ { get; }

    internal bool HomeZRelative { get; }

    internal static DanmakuCeremonialBeastActor? TryCapture(MonsterModel monster)
    {
        var creatureNode = NCombatRoom.Instance?.GetCreatureNode(monster.Creature);
        var visuals = creatureNode?.Visuals;
        var body = visuals?.GetCurrentBody();
        if (body == null || !GodotObject.IsInstanceValid(body))
            return null;

        var spine = FindSpine(body) as Node2D ?? FindSpine(visuals) as Node2D;
        var motion = spine != null && GodotObject.IsInstanceValid(spine) ? spine : body;
        var canvasOrigin = motion.GetGlobalTransformWithCanvas().Origin;
        var bounds = visuals!.Bounds;
        Rect2 rect;
        if (bounds is Control control && GodotObject.IsInstanceValid(control))
            rect = control.GetGlobalRect();
        else
            rect = new Rect2(canvasOrigin - new Vector2(90f, 140f), new Vector2(180f, 180f));

        return new DanmakuCeremonialBeastActor(
            monster,
            body,
            motion,
            creatureNode,
            visuals,
            body.GlobalPosition,
            motion.Position,
            body.Position,
            body.Scale,
            body.Rotation,
            body.Modulate,
            body.ZIndex,
            body.ZAsRelative,
            rect.Position - canvasOrigin,
            rect.Size);
    }

    internal void Lift()
    {
        if (!GodotObject.IsInstanceValid(Body))
            return;

        Body.ZAsRelative = false;
        Body.ZIndex = BodyZ;
        Body.Visible = true;
        if (_motion != Body && GodotObject.IsInstanceValid(_motion))
        {
            _motion.ZAsRelative = false;
            _motion.ZIndex = BodyZ;
            _motion.Visible = true;
        }
    }

    internal Rect2 BodyGlobalRect
    {
        get
        {
            if (!GodotObject.IsInstanceValid(Body))
                return new Rect2(HomeGlobal, _boundsSize);

            return new Rect2(CanvasOrigin() + _boundsOffset, _boundsSize);
        }
    }

    /// <summary>骨骼前缘还没量到。多等几帧，避免把脚底当成鹿头锁死。</summary>
    internal bool BonesPending => _bones == null && _boneAttempts < BoneAttempts;

    /// <summary>骨骼或挂点在屏幕上的横向跨度。回退距离不算。</summary>
    internal float LeadSpread => Sample().SkeletonSpread;

    /// <summary>朝左的鹿头，40×40 DR px。冲刺期间用图案自己的头坐标，不读动画根运动。</summary>
    internal Rect2 HitboxGlobal
    {
        get
        {
            var size = 40f * DanmakuOrangeSoulAssets.PixelScale;
            if (_owned && _hasPose)
                return new Rect2(new Vector2(_targetX, _targetY - size * 0.5f), new Vector2(size, size));

            var lead = Sample().Lead;
            return new Rect2(new Vector2(lead.X, lead.Y - size * 0.5f), new Vector2(size, size));
        }
    }

    /// <summary>蓝雾用的本体包围盒，含鹿头，不单用意图框。</summary>
    internal Rect2 VisualGlobalRect => Sample().Visual;

    internal void MoveBy(Vector2 canvasDelta)
    {
        if (canvasDelta == Vector2.Zero)
            return;

        var node = Motion();
        if (!GodotObject.IsInstanceValid(node))
            return;

        var origin = node.GetGlobalTransformWithCanvas().Origin;
        PlaceCanvasOrigin(node, origin + canvasDelta);
        _sampleFrame = ulong.MaxValue;
    }

    internal void MoveHitboxLeftTo(float canvasX)
    {
        if (_owned && _hasPose)
        {
            _targetX = canvasX;
            ApplyPin();
            return;
        }

        var hit = HitboxGlobal;
        MoveBy(new Vector2(canvasX - hit.Position.X, 0f));
    }

    /// <summary>
    /// 冲刺期间每帧都把绘制节点钉回图案坐标。
    /// ProcessFrame 往往早于 Spine / Tween 的 _process，所以再挂一个延迟回调，画之前重钉一次。
    /// </summary>
    internal void BeginOwnedMotion()
    {
        if (_owned)
            return;

        _owned = true;
        _hasPose = false;
        _clock = 1f;
        _holdOrigin = MotionOrigin();
        _spine = FindSpine(_motion) ?? FindSpine(Body);
        CaptureAnimPlayers(_creature);
        CaptureAnimPlayers(_visuals);
        TryFlattenRootMotion();
        SetWorldTimeScale(1f);

        if (!GodotObject.IsInstanceValid(_motion) || !_motion.IsInsideTree())
            return;

        _pinTree = _motion.GetTree();
        _deferredPin = Callable.From(DeferredPin);
        if (_pinTree != null && !_pinTree.IsConnected(SceneTree.SignalName.ProcessFrame, _deferredPin.Value))
        {
            _pinTree.Connect(
                SceneTree.SignalName.ProcessFrame,
                _deferredPin.Value,
                (uint)GodotObject.ConnectFlags.Deferred);
        }
    }

    internal void SetChargeTarget(bool hasPose, float headLeft, float headY, float clockScale)
    {
        _hasPose = hasPose;
        _targetX = headLeft;
        _targetY = headY;
        _clock = Mathf.Max(0f, clockScale);
        if (!_owned)
            return;

        SetWorldTimeScale(_clock);
        ApplyPlayerClock(_clock);
        TryLoopChargeAnim();
        ApplyPin();
    }

    internal void MoveHitboxCenterYTo(float globalY)
    {
        var hit = HitboxGlobal;
        MoveBy(new Vector2(0f, globalY - hit.GetCenter().Y));
    }

    internal void SetWorldTimeScale(float scale)
    {
        scale = Mathf.Max(0f, scale);
        try
        {
            var state = NCombatRoom.Instance?.GetCreatureNode(Monster.Creature)?.SpineAnimation.GetAnimationState();
            if (state != null)
            {
                var stateType = state.GetType();
                var stateScale = stateType.GetProperty("TimeScale", BindingFlags.Instance | BindingFlags.Public);
                WriteScale(stateScale, state, scale);
                var current = stateType.GetMethod("GetCurrent", BindingFlags.Instance | BindingFlags.Public);
                var track = current?.Invoke(state, [0]);
                if (track != null)
                    WriteScale(track.GetType().GetProperty("TimeScale", BindingFlags.Instance | BindingFlags.Public), track, scale);
            }
        }
        catch (Exception)
        {
            // 取不到轨道时鹿仍按位移走。
        }

        try
        {
            var spine = _spine ?? FindSpine(Body);
            _spine = spine;
            if (spine == null || !spine.HasMethod("get_animation_state"))
                return;

            if (_animState == null || !GodotObject.IsInstanceValid(_animState))
                _animState = spine.Call("get_animation_state").AsGodotObject();

            _animState?.Set("time_scale", scale);
            if (_animState != null && _animState.HasMethod("get_current"))
            {
                var track = _animState.Call("get_current", 0).AsGodotObject();
                track?.Set("time_scale", scale);
            }
        }
        catch (Exception)
        {
            _animState = null;
        }
    }

    internal void Trigger(string animation)
    {
        if (Monster.Creature == null)
            return;

        try
        {
            _ = CreatureCmd.TriggerAnim(Monster.Creature, animation, 0f);
        }
        catch (Exception)
        {
            // 动画名对不上时不打断冲撞。
        }
    }

    internal void SetFog(Color color, float alpha)
    {
        if (alpha <= 0.001f)
        {
            ClearFog();
            return;
        }

        var target = FogTarget();
        if (target == null)
            return;

        _fogMaterial ??= new ShaderMaterial { Shader = FogShader };
        if (_savedSpineMaterial == null)
            _savedSpineMaterial = target.Material;
        _fogMaterial.SetShaderParameter("fog_color", color);
        _fogMaterial.SetShaderParameter("fog_alpha", alpha);
        target.Material = _fogMaterial;
    }

    internal void SetBlueFog() => SetFog(FogBlue, 0.8f);

    internal void ClearFog()
    {
        if (_fogTarget != null && GodotObject.IsInstanceValid(_fogTarget))
            _fogTarget.Material = _savedSpineMaterial;

        _savedSpineMaterial = null;
    }

    internal void SpawnWindupLines()
    {
        FreeWindupLines();
        _windupLines = DanmakuCeremonialBeastPresentation.SpawnWindupLines();
    }

    internal void FreeWindupLines()
    {
        if (_windupLines != null && GodotObject.IsInstanceValid(_windupLines))
        {
            if (_windupLines is CanvasItem item)
                item.Visible = false;

            _windupLines.QueueFree();
        }

        _windupLines = null;
    }

    internal void RestoreImmediate()
    {
        EndOwnedMotion();
        ClearFog();
        FreeWindupLines();
        SetWorldTimeScale(1f);
        if (GodotObject.IsInstanceValid(_motion))
        {
            _motion.Position = _motionHomePosition;
            if (_motion != Body)
            {
                _motion.ZIndex = _motionHomeZ;
                _motion.ZAsRelative = _motionHomeZRelative;
            }
        }

        if (!GodotObject.IsInstanceValid(Body))
            return;

        Body.Visible = true;
        Body.Position = _bodyHomePosition;
        if (_motion == Body)
            Body.GlobalPosition = HomeGlobal;

        Body.Scale = HomeScale;
        Body.Rotation = HomeRotation;
        Body.Modulate = HomeModulate;
        Body.ZIndex = HomeZ;
        Body.ZAsRelative = HomeZRelative;
        _sampleFrame = ulong.MaxValue;
    }

    private void EndOwnedMotion()
    {
        _owned = false;
        _hasPose = false;
        if (_pinTree != null && _deferredPin is { } pin && GodotObject.IsInstanceValid(_pinTree))
        {
            if (_pinTree.IsConnected(SceneTree.SignalName.ProcessFrame, pin))
                _pinTree.Disconnect(SceneTree.SignalName.ProcessFrame, pin);
        }

        _pinTree = null;
        _deferredPin = null;
        foreach (var (player, speed) in _players)
        {
            if (GodotObject.IsInstanceValid(player))
                player.SpeedScale = speed;
        }

        _players.Clear();
    }

    private void DeferredPin()
    {
        if (!_owned)
            return;

        SetWorldTimeScale(_clock);
        ApplyPlayerClock(_clock);
        ApplyPin();
        if (!_hasPose || float.IsNaN(LastMeshX) || Mathf.Abs(LastMeshX - _targetX) <= 24f)
            return;

        GD.Print(
            "[BBT plow] pin-miss meshX="
            + LastMeshX.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
            + " targetX="
            + _targetX.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
            + " via="
            + MeasureNote);
    }

    private void ApplyPin()
    {
        var node = Motion();
        if (!GodotObject.IsInstanceValid(node))
            return;

        TryFlattenRootMotion();
        if (!_offsetLocked || !_hasPose)
        {
            PlaceCanvasOrigin(node, _holdOrigin);
            LastMeshX = float.NaN;
            _sampleFrame = ulong.MaxValue;
            return;
        }

        // 头相对身体的偏移在起手量一次。之后只挪身体，不再每帧重采骨骼。
        PlaceCanvasOrigin(node, AnchorCanvas());
        LastMeshX = _targetX;
        _sampleFrame = ulong.MaxValue;
    }

    private Vector2 AnchorCanvas() =>
        _lockedOrigin + new Vector2(_targetX - _lockedHead.X, _targetY - _lockedHead.Y);

    private Node2D Motion() =>
        GodotObject.IsInstanceValid(_motion) ? _motion : Body;

    private Vector2 MotionOrigin()
    {
        var node = Motion();
        return GodotObject.IsInstanceValid(node)
            ? node.GetGlobalTransformWithCanvas().Origin
            : HomeGlobal;
    }

    private static void PlaceCanvasOrigin(Node2D node, Vector2 canvasOrigin)
    {
        if (!GodotObject.IsInstanceValid(node))
            return;

        if (!node.TopLevel && node.GetParent() is CanvasItem parent && parent.IsInsideTree())
        {
            node.Position = parent.GetGlobalTransformWithCanvas().AffineInverse() * canvasOrigin;
            return;
        }

        var before = node.GetGlobalTransformWithCanvas().Origin;
        node.GlobalPosition += canvasOrigin - before;
    }

    private void CaptureAnimPlayers(Node? root)
    {
        if (root == null || !GodotObject.IsInstanceValid(root))
            return;

        if (root is AnimationPlayer player && _players.TrueForAll(pair => pair.Player != player))
            _players.Add((player, player.SpeedScale));

        foreach (var child in root.GetChildren())
        {
            if (child is Node node)
                CaptureAnimPlayers(node);
        }
    }

    private void TryLoopChargeAnim()
    {
        if (_loopArmed || _animState == null || !_animState.HasMethod("get_current"))
            return;

        try
        {
            var track = _animState.Call("get_current", 0).AsGodotObject();
            if (track == null || !track.HasMethod("get_animation"))
                return;

            var anim = track.Call("get_animation").AsGodotObject();
            if (anim == null || !anim.HasMethod("get_name"))
                return;

            var name = anim.Call("get_name").AsString().ToLowerInvariant();
            if (name.Contains("hit") || name.Contains("end") || name.Contains("idle"))
                return;

            if (!name.Contains("plow") && !name.Contains("run") && !name.Contains("walk") && !name.Contains("charge"))
                return;

            if (track.HasMethod("set_loop"))
                track.Call("set_loop", true);

            _loopArmed = true;
        }
        catch (Exception)
        {
            // 读不到动画名就让原片段播完，位移仍然由图案接管。
        }
    }

    private void ApplyPlayerClock(float clock)
    {
        foreach (var (player, _) in _players)
        {
            if (GodotObject.IsInstanceValid(player))
                player.SpeedScale = clock;
        }
    }

    /// <summary>
    /// 只在能重建网格时把根骨打回 setup。否则网格仍是冲刺姿势，测量会和画面脱节。
    /// </summary>
    private bool TryFlattenRootMotion()
    {
        var spine = _spine ?? FindSpine(_motion) ?? FindSpine(Body);
        _spine = spine;
        if (spine == null || !GodotObject.IsInstanceValid(spine))
            return false;

        if (!spine.HasMethod("update_mesh") && !spine.HasMethod("update_meshes"))
            return false;

        try
        {
            EnsureSkeleton(spine);
            if (_skeleton == null)
                return false;

            if (_skeleton.HasMethod("set_x"))
                _skeleton.Call("set_x", 0f);
            if (_skeleton.HasMethod("set_y"))
                _skeleton.Call("set_y", 0f);

            EnsureRootBone();
            if (_rootBone != null && _rootBone.HasMethod("set_to_setup_pose"))
                _rootBone.Call("set_to_setup_pose");

            if (_skeleton.HasMethod("update_world_transform"))
                _skeleton.Call("update_world_transform");

            if (spine.HasMethod("update_mesh"))
                spine.Call("update_mesh");
            else
                spine.Call("update_meshes");

            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void EnsureRootBone()
    {
        if (_rootBone != null && GodotObject.IsInstanceValid(_rootBone))
            return;

        if (_skeleton == null || _rootAttempts >= BoneAttempts)
            return;

        _rootAttempts++;
        try
        {
            if (_skeleton.HasMethod("get_root_bone"))
                _rootBone = _skeleton.Call("get_root_bone").AsGodotObject();
            else if (_skeleton.HasMethod("find_bone"))
                _rootBone = _skeleton.Call("find_bone", "root").AsGodotObject();
        }
        catch (Exception)
        {
            _rootBone = null;
        }
    }

    private void EnsureSkeleton(Node spine)
    {
        try
        {
            if ((_skeleton == null || !GodotObject.IsInstanceValid(_skeleton))
                && _boneAttempts < BoneAttempts
                && spine.HasMethod("get_skeleton"))
            {
                _boneAttempts++;
                _skeleton = spine.Call("get_skeleton").AsGodotObject();
            }

            if (!_bonesFetched
                && _skeleton != null
                && GodotObject.IsInstanceValid(_skeleton)
                && _skeleton.HasMethod("get_bones")
                && _boneAttempts < BoneAttempts)
            {
                var bones = _skeleton.Call("get_bones").AsGodotArray();
                if (bones != null)
                {
                    _bonesFetched = true;
                    _bones = bones;
                }
                else
                {
                    _boneAttempts++;
                }
            }
        }
        catch (Exception)
        {
            _skeleton = null;
            _bones = null;
        }
    }

    private Vector2 CanvasOrigin()
    {
        var node = Motion();
        return GodotObject.IsInstanceValid(node)
            ? node.GetGlobalTransformWithCanvas().Origin
            : HomeGlobal;
    }

    private DeerSample Sample()
    {
        var frame = Engine.GetProcessFrames();
        if (_sampleFrame == frame)
            return _sample;

        _sampleFrame = frame;
        _sample = ComputeSample();
        return _sample;
    }

    private DeerSample ComputeSample()
    {
        var origin = CanvasOrigin();
        var bounds = new Rect2(origin + _boundsOffset, _boundsSize);
        if (_offsetLocked)
        {
            var head = _lockedHead + (origin - _lockedOrigin);
            var lockedMin = new Vector2(
                Mathf.Min(head.X, bounds.Position.X),
                Mathf.Min(head.Y - 40f, bounds.Position.Y));
            var lockedMax = new Vector2(
                Mathf.Max(head.X + 80f, bounds.End.X),
                Mathf.Max(head.Y + 40f, bounds.End.Y));
            return new DeerSample
            {
                Lead = head,
                SkeletonSpread = Mathf.Max(bounds.Size.X, 48f),
                Visual = new Rect2(lockedMin, lockedMax - lockedMin),
            };
        }

        if (!TryMeasureCloud(out var headX, out var headY, out var visual))
        {
            return new DeerSample
            {
                Lead = new Vector2(bounds.Position.X, bounds.GetCenter().Y),
                SkeletonSpread = 0f,
                Visual = bounds,
            };
        }

        var min = new Vector2(
            Mathf.Min(visual.Position.X, bounds.Position.X),
            Mathf.Min(visual.Position.Y, bounds.Position.Y));
        var max = new Vector2(
            Mathf.Max(visual.End.X, bounds.End.X),
            Mathf.Max(visual.End.Y, bounds.End.Y));
        return new DeerSample
        {
            Lead = new Vector2(headX, headY),
            SkeletonSpread = visual.Size.X,
            Visual = new Rect2(min, max - min),
        };
    }

    /// <summary>
    /// 把绘制节点按回进场时的站位，量一次头相对身体原点的偏移，然后锁死。
    /// 冲刺过程不再重采骨骼，避免 <c>via=rejected</c> 把身子来回拽。
    /// </summary>
    internal bool TryLockHead(out float headLeft, out float headY)
    {
        if (_offsetLocked)
        {
            headLeft = _lockedHead.X;
            headY = _lockedHead.Y;
            return true;
        }

        headLeft = 0f;
        headY = 0f;
        var node = Motion();
        if (!GodotObject.IsInstanceValid(node) || !node.IsInsideTree())
            return false;

        PlaceCanvasOrigin(node, _holdOrigin);
        TryFlattenRootMotion();
        var measured = TryMeasureCloud(out headLeft, out headY, out _);
        if (!measured)
        {
            _lockAttempts++;
            if (BonesPending || _lockAttempts < 8)
                return false;

            headLeft = _holdOrigin.X + _boundsOffset.X;
            headY = _holdOrigin.Y + _boundsOffset.Y + _boundsSize.Y * 0.5f;
            MeasureNote = "bounds";
        }

        var origin = node.GetGlobalTransformWithCanvas().Origin;
        _offsetLocked = true;
        _lockedOrigin = origin;
        _lockedHead = new Vector2(headLeft, headY);
        _sampleFrame = ulong.MaxValue;
        GD.Print(
            "[BBT plow] lock headX="
            + headLeft.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
            + " originX="
            + origin.X.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
            + " offX="
            + (headLeft - origin.X).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
            + " boundsX="
            + (_holdOrigin.X + _boundsOffset.X).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
            + " via="
            + MeasureNote);
        return true;
    }

    private bool TryMeasureCloud(out float headLeft, out float headY, out Rect2 visual)
    {
        headLeft = 0f;
        headY = 0f;
        visual = default;
        var sprite = Motion();
        if (!GodotObject.IsInstanceValid(sprite) || !sprite.IsInsideTree())
            return false;

        var bones = new List<Vector2>(48);
        CollectBoneLocals(sprite, bones);
        var boundLocals = new List<Vector2>(4);
        CollectBoundLocals(boundLocals);
        var origin = sprite.GetGlobalTransformWithCanvas().Origin;
        var xf = sprite.GetGlobalTransformWithCanvas();
        HeadCloud cloud = default;
        var found = false;
        if (bones.Count >= 2)
            found = TryPickCloud(bones, origin, xf, out cloud);
        if (!found && boundLocals.Count >= 2)
            found = TryPickCloud(boundLocals, origin, xf, out cloud);
        if (!found)
        {
            var children = new List<Vector2>(8);
            CollectVisualPoints(children, origin);
            found = TryCloud(children, origin, point => point, "child", out cloud);
        }

        if (!found)
        {
            MeasureNote = bones.Count == 0 ? "nobones" : "rejected";
            return false;
        }

        headLeft = cloud.MinX;
        headY = cloud.LeadY;
        visual = cloud.Visual;
        MeasureNote = string.IsNullOrEmpty(cloud.Via) ? "cloud" : cloud.Via;
        if (!_loggedMeasure)
        {
            _loggedMeasure = true;
            GD.Print(
                $"[BBT plow] measure via={cloud.Via} spread={cloud.Spread.ToString("0", System.Globalization.CultureInfo.InvariantCulture)} bones={bones.Count}");
        }

        return true;
    }

    private void CollectBoneLocals(Node2D sprite, List<Vector2> locals)
    {
        var spine = _spine ?? FindSpine(sprite) ?? FindSpine(Body);
        _spine = spine;
        if (spine == null || !GodotObject.IsInstanceValid(spine))
            return;

        EnsureSkeleton(spine);
        if (_bones == null)
            return;

        foreach (var item in _bones)
        {
            var bone = item.AsGodotObject();
            if (bone == null || !bone.HasMethod("get_world_x") || !bone.HasMethod("get_world_y"))
                continue;

            try
            {
                locals.Add(new Vector2(
                    bone.Call("get_world_x").AsSingle(),
                    bone.Call("get_world_y").AsSingle()));
            }
            catch (Exception)
            {
                // 这根骨骼失效就跳过。
            }
        }
    }

    private void CollectBoundLocals(List<Vector2> locals)
    {
        if (_skeleton == null || !_skeleton.HasMethod("get_bounds"))
            return;

        try
        {
            var bounds = _skeleton.Call("get_bounds").AsRect2();
            if (bounds.Size.X < 1f && bounds.Size.Y < 1f)
                return;

            locals.Add(bounds.Position);
            locals.Add(new Vector2(bounds.End.X, bounds.Position.Y));
            locals.Add(bounds.End);
            locals.Add(new Vector2(bounds.Position.X, bounds.End.Y));
        }
        catch (Exception)
        {
            // 没有包围盒就只用骨骼。
        }
    }

    private static bool TryPickCloud(
        List<Vector2> locals,
        Vector2 origin,
        Transform2D canvas,
        out HeadCloud cloud)
    {
        cloud = default;
        if (TryCloud(locals, origin, p => canvas * p, "xf", out cloud))
            return true;
        if (TryCloud(locals, origin, p => canvas * new Vector2(p.X, -p.Y), "xf-y", out cloud))
            return true;
        if (TryCloud(locals, origin, p => origin + p, "local", out cloud))
            return true;
        if (TryCloud(locals, origin, p => origin + new Vector2(p.X, -p.Y), "local-y", out cloud))
            return true;
        return TryCloud(locals, origin, p => p, "raw", out cloud);
    }

    private static bool TryCloud(
        List<Vector2> locals,
        Vector2 origin,
        Func<Vector2, Vector2> map,
        string via,
        out HeadCloud cloud)
    {
        cloud = default;
        var minX = float.MaxValue;
        var maxX = float.MinValue;
        var minY = float.MaxValue;
        var maxY = float.MinValue;
        var sum = Vector2.Zero;
        var count = 0;
        foreach (var local in locals)
        {
            var point = map(local);
            if (!float.IsFinite(point.X) || !float.IsFinite(point.Y))
                continue;

            count++;
            sum += point;
            minX = Mathf.Min(minX, point.X);
            maxX = Mathf.Max(maxX, point.X);
            minY = Mathf.Min(minY, point.Y);
            maxY = Mathf.Max(maxY, point.Y);
        }

        if (count < 2)
            return false;

        var spread = maxX - minX;
        var centroid = sum / count;
        // 鹿可以很高很宽，但头仍应落在身体附近。双重画布变换会把点甩到屏幕外。
        var nearBody = Mathf.Abs(minX - origin.X) <= 2800f && Mathf.Abs(centroid.Y - origin.Y) <= 2800f;
        if (spread < 48f || spread > 6000f || !nearBody)
            return false;

        var front = minX + 64f;
        var ySum = 0f;
        var yCount = 0;
        foreach (var local in locals)
        {
            var point = map(local);
            if (point.X < minX - 1f || point.X > front)
                continue;

            ySum += point.Y;
            yCount++;
        }

        cloud = new HeadCloud
        {
            MinX = minX,
            LeadY = yCount > 0 ? ySum / yCount : centroid.Y,
            Spread = spread,
            Visual = new Rect2(minX, minY, maxX - minX, maxY - minY),
            Via = via,
        };
        return true;
    }

    private readonly struct HeadCloud
    {
        internal float MinX { get; init; }

        internal float LeadY { get; init; }

        internal float Spread { get; init; }

        internal Rect2 Visual { get; init; }

        internal string Via { get; init; }
    }

    private void CollectVisualPoints(List<Vector2> points, Vector2 origin)
    {
        if (!GodotObject.IsInstanceValid(_visuals))
            return;

        foreach (var child in _visuals.GetChildren())
        {
            if (child is not Node2D node || node == Body || !GodotObject.IsInstanceValid(node))
                continue;

            if (IsUtilityName(node.Name))
                continue;

            var point = node.GetGlobalTransformWithCanvas().Origin;
            if (point.DistanceSquaredTo(origin) > 1400f * 1400f)
                continue;

            points.Add(point);
        }
    }

    private static bool IsUtilityName(string name)
    {
        var n = name.ToLowerInvariant();
        return n.Contains("bound")
            || n.Contains("health")
            || n.Contains("intent")
            || n.Contains("shadow")
            || n.Contains("label")
            || n.Contains("hp");
    }

    private CanvasItem? FogTarget()
    {
        if (_fogTarget != null && GodotObject.IsInstanceValid(_fogTarget))
            return _fogTarget;

        var spine = FindSpine(Body);
        _fogTarget = spine as CanvasItem ?? Body;
        return _fogTarget;
    }

    private static void WriteScale(PropertyInfo? property, object target, float scale)
    {
        if (property is not { CanWrite: true })
            return;

        if (property.PropertyType == typeof(float))
            property.SetValue(target, scale);
        else if (property.PropertyType == typeof(double))
            property.SetValue(target, (double)scale);
    }

    private static Node? FindSpine(Node node)
    {
        if (!GodotObject.IsInstanceValid(node))
            return null;

        if (node.GetClass() == "SpineSprite")
            return node;

        foreach (var child in node.GetChildren())
        {
            if (child is not Node childNode)
                continue;

            var found = FindSpine(childNode);
            if (found != null)
                return found;
        }

        return null;
    }

    private static Shader FogShader { get; } = new()
    {
        Code =
            """
            shader_type canvas_item;
            render_mode unshaded;
            uniform vec4 fog_color : source_color = vec4(0.0, 0.286, 0.6, 1.0);
            uniform float fog_alpha = 0.8;
            void fragment() {
                vec4 tex = texture(TEXTURE, UV);
                float a = clamp(fog_alpha, 0.0, 1.0);
                vec3 fog = fog_color.rgb;
                vec3 col = mix(tex.rgb, fog, a);
                col += fog * a;
                COLOR = vec4(col, tex.a * COLOR.a);
            }
            """,
    };
}

/// <summary>原版犁地起手 / 收招。弹幕只替换中间的伤害和震屏。</summary>
internal static class DanmakuCeremonialBeastPresentation
{
    internal const string PlowSfx = "event:/sfx/enemy/enemy_attacks/ceremonial_beast/ceremonial_beast_plow";

    internal const string PlowEndSfx = "event:/sfx/enemy/enemy_attacks/ceremonial_beast/ceremonial_beast_plow_end";

    internal static void SetInMidCharge(MonsterModel monster, bool value)
    {
        var property = monster.GetType().GetProperty(
            "InMidCharge",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (property is { CanWrite: true } && property.PropertyType == typeof(bool))
            property.SetValue(monster, value);
    }

    internal static void PlayPlowSfx()
    {
        if (TestMode.IsOff)
            SfxCmd.Play(PlowSfx);
    }

    internal static void PlayPlowEnd()
    {
        if (TestMode.IsOff)
            SfxCmd.Play(PlowEndSfx);
    }

    /// <summary>
    /// 挂到战斗特效层，不挂到会翻转、放大的 Spine 上。
    /// 挂在身上时负缩放会把横线甩到屏幕右下，拉成绿色长条。
    /// </summary>
    internal static Node? SpawnWindupLines()
    {
        Node? lines;
        try
        {
            lines = NHorizontalLinesVfx.Create(new Color("BFFFC880"), 1.2, movingRightwards: false);
        }
        catch (Exception)
        {
            return null;
        }

        if (lines == null || !GodotObject.IsInstanceValid(lines))
            return null;

        var parent = NCombatRoom.Instance?.CombatVfxContainer;
        if (parent == null || !GodotObject.IsInstanceValid(parent))
        {
            lines.QueueFree();
            return null;
        }

        var current = lines.GetParent();
        if (current != parent)
        {
            current?.RemoveChild(lines);
            parent.AddChildSafely(lines);
            if (lines is Node2D node)
            {
                node.TopLevel = false;
                node.Scale = Vector2.One;
                node.Rotation = 0f;
                if (current != null)
                    node.Position = Vector2.Zero;
            }
        }

        return lines;
    }
}

internal readonly struct DeerSample
{
    internal Vector2 Lead { get; init; }

    internal float SkeletonSpread { get; init; }

    internal Rect2 Visual { get; init; }
}
