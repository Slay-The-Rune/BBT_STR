using Godot;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat;

/// <summary>
/// 史莱姆 Spine 的手脚：藏原版子弹槽、改骨骼、读骨骼位置、接动画事件、按进度冻结 / 接着播。
/// 改骨骼都放在 <c>before_world_transforms_change</c> 里做：动画已经套过这一帧，世界矩阵还没算，写进去不会被冲掉。
/// </summary>
internal sealed class DanmakuSlimeSpine : IDisposable
{
    private readonly NCreatureVisuals _visuals;
    private readonly MegaSprite _sprite;
    private readonly MegaSkeleton? _skeleton;
    private readonly Dictionary<string, MegaBone?> _bones = new();
    private readonly HashSet<string> _hiddenSlots = [];
    private readonly Callable _beforeWorldCallable;
    private readonly Callable _eventCallable;
    private bool _beforeWorldHooked;
    private bool _eventHooked;
    private bool _disposed;

    /// <summary>spine-godot 世界坐标相对 SpineSprite 节点；Y 朝向第一次读骨骼时和 <c>GetGlobalBoneTransform</c> 对一次。</summary>
    private float _worldYSign = 1f;
    private bool _ySignResolved;

    /// <summary>下一次读骨骼时重新对 Y 朝向。被拽出屏幕时对上的符号不要带到尾钩上。</summary>
    internal void ResetWorldYSign() => _ySignResolved = false;

    private DanmakuSlimeSpine(NCreatureVisuals visuals, MegaSprite sprite)
    {
        _visuals = visuals;
        _sprite = sprite;
        _skeleton = sprite.GetSkeleton();
        _beforeWorldCallable = Callable.From<GodotObject>(_ => OnBeforeWorld());
        _eventCallable = Callable.From<GodotObject, GodotObject, GodotObject, GodotObject>(
            (_, _, _, spineEvent) => OnEvent(spineEvent));
    }

    /// <summary>每帧动画套用之后、世界矩阵之前调用。</summary>
    internal Action? BeforeWorld { get; set; }

    internal event Action<string>? AnimationEvent;

    internal NCreatureVisuals Visuals => _visuals;

    internal static DanmakuSlimeSpine? TryCreate(Creature creature)
    {
        var visuals = NCombatRoom.Instance?.GetCreatureNode(creature)?.Visuals;
        if (visuals == null || !GodotObject.IsInstanceValid(visuals))
            return null;

        var sprite = visuals.SpineBody;
        if (sprite == null)
            return null;

        var spine = new DanmakuSlimeSpine(visuals, sprite);
        spine.HookBeforeWorld();
        return spine;
    }

    internal bool IsValid => !_disposed && GodotObject.IsInstanceValid(_visuals);

    /// <summary>从下一帧起一直藏住这些槽（清附件、透明）。原版附件时间轴每帧会再挂上，所以每帧都清。</summary>
    internal void HideSlot(string slotName)
    {
        _hiddenSlots.Add(slotName);
        ClearSlot(slotName);
    }

    internal void ShowSlot(string slotName)
    {
        if (_hiddenSlots.Remove(slotName))
            SetSlotColor(slotName, Colors.White);
    }

    internal void HookEvents()
    {
        if (_eventHooked || _disposed)
            return;

        _eventHooked = _sprite.ConnectAnimationEvent(_eventCallable) == Error.Ok;
    }

    internal MegaTrackEntry? CurrentTrack()
    {
        try
        {
            return _visuals.SpineBody?.GetAnimationState()?.GetCurrent(0);
        }
        catch
        {
            return null;
        }
    }

    internal string? CurrentAnimationName()
    {
        try
        {
            return CurrentTrack()?.GetAnimationName();
        }
        catch
        {
            return null;
        }
    }

    internal void SetBoneRotation(string bone, float degrees) => FindBone(bone)?.SetRotation(degrees);

    internal void SetBoneScaleX(string bone, float scaleX) => FindBone(bone)?.SetScaleX(scaleX);

    internal float ReadBone(string bone, string getter, float fallback = 0f)
    {
        var native = FindBone(bone)?.BoundObject;
        if (native == null || !GodotObject.IsInstanceValid(native) || !native.HasMethod(getter))
            return fallback;

        return native.Call(getter).AsSingle();
    }

    /// <summary>骨骼原点在弹场里的位置。</summary>
    internal bool TryBoneField(string bone, out Vector2 field)
    {
        field = default;
        var global = _sprite.GetGlobalBoneTransform(bone);
        if (global is not { } xf)
            return false;

        var local = DanmakuCoordBridge.TryGlobalToBulletField(xf.Origin);
        if (local == null)
            return false;

        field = local.Value;
        return true;
    }

    /// <summary>
    /// 骨骼从原点到末端（长 <paramref name="length"/>，骨骼本地单位，含骨骼缩放）在全局坐标里的两端。
    /// 方向用世界矩阵 a/c 列，不用 <c>GetGlobalBoneTransform</c> 的基向量：拉长 X 时那边的基会被非均匀缩放拧歪。
    /// </summary>
    internal bool TryBoneSegmentGlobal(string bone, float length, out Vector2 origin, out Vector2 tip)
    {
        origin = tip = default;
        var native = FindBone(bone)?.BoundObject;
        if (native == null || !GodotObject.IsInstanceValid(native) || !native.HasMethod("get_a"))
            return false;

        if (_sprite.BoundObject is not Node2D node || !GodotObject.IsInstanceValid(node))
            return false;

        if (_sprite.GetGlobalBoneTransform(bone) is not { } reference)
            return false;

        var wx = native.Call("get_world_x").AsSingle();
        var wy = native.Call("get_world_y").AsSingle();
        var a = native.Call("get_a").AsSingle();
        var c = native.Call("get_c").AsSingle();
        var xf = node.GetGlobalTransform();
        if (!_ySignResolved)
        {
            var asIs = xf * new Vector2(wx, wy);
            var flipped = xf * new Vector2(wx, -wy);
            _worldYSign = asIs.DistanceSquaredTo(reference.Origin) <= flipped.DistanceSquaredTo(reference.Origin) ? 1f : -1f;
            _ySignResolved = true;
        }

        origin = reference.Origin;
        tip = origin + xf.BasisXform(new Vector2(a, c * _worldYSign) * length);
        return true;
    }

    /// <summary>当前轨道冻在 <paramref name="seconds"/>。</summary>
    internal bool Freeze(float seconds)
    {
        var track = CurrentTrack();
        if (track == null)
            return false;

        track.SetMixDuration(0f);
        track.SetTimeScale(0f);
        track.SetTrackTime(seconds);
        return true;
    }

    /// <summary>从 <paramref name="seconds"/> 接着正常速度播。</summary>
    internal void ResumeFrom(float seconds)
    {
        var track = CurrentTrack();
        if (track == null)
            return;

        track.SetTrackTime(seconds);
        track.SetTimeScale(1f);
    }

    internal float TrackTime()
    {
        try
        {
            return CurrentTrack()?.GetTrackTime() ?? 0f;
        }
        catch
        {
            return 0f;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        BeforeWorld = null;
        AnimationEvent = null;
        try
        {
            if (_beforeWorldHooked)
                _sprite.DisconnectBeforeWorldTransformsChange(_beforeWorldCallable);
            if (_eventHooked)
                _sprite.DisconnectAnimationEvent(_eventCallable);
        }
        catch
        {
            // 节点已经释放时断开会抛，这时本来也不会再回调。
        }

        _beforeWorldHooked = false;
        _eventHooked = false;
        foreach (var bone in _bones.Values)
            bone?.Dispose();
        _bones.Clear();
        _skeleton?.Dispose();
    }

    private void HookBeforeWorld()
    {
        _beforeWorldHooked = _sprite.ConnectBeforeWorldTransformsChange(_beforeWorldCallable) == Error.Ok;
    }

    private void OnBeforeWorld()
    {
        if (_disposed || !GodotObject.IsInstanceValid(_visuals))
            return;

        foreach (var slot in _hiddenSlots)
            ClearSlot(slot);

        try
        {
            BeforeWorld?.Invoke();
        }
        catch (Exception e)
        {
            MainFile.Logger.Warn($"DanmakuSlimeSpine: before-world hook failed: {e.Message}");
            BeforeWorld = null;
        }
    }

    private void OnEvent(GodotObject spineEvent)
    {
        if (_disposed)
            return;

        string? name;
        try
        {
            name = new MegaEvent(spineEvent).GetData().GetEventName();
        }
        catch
        {
            return;
        }

        if (!string.IsNullOrEmpty(name))
            AnimationEvent?.Invoke(name);
    }

    private MegaBone? FindBone(string name)
    {
        if (_disposed || _skeleton == null)
            return null;

        if (_bones.TryGetValue(name, out var cached))
            return cached;

        MegaBone? bone = null;
        try
        {
            bone = _skeleton.FindBone(name);
        }
        catch
        {
            // 没有这根骨骼。
        }

        _bones[name] = bone;
        return bone;
    }

    private void ClearSlot(string slotName)
    {
        var slot = FindSlot(slotName);
        if (slot == null)
            return;

        try
        {
            if (slot.HasMethod("set_attachment"))
                slot.Call("set_attachment", default(Variant));
            if (slot.HasMethod("set_color"))
                slot.Call("set_color", new Color(1f, 1f, 1f, 0f));
        }
        catch
        {
            // 槽接口和预期不一致时就不藏，顶多看到原版那颗。
        }
    }

    private void SetSlotColor(string slotName, Color color)
    {
        var slot = FindSlot(slotName);
        if (slot == null || !slot.HasMethod("set_color"))
            return;

        try
        {
            slot.Call("set_color", color);
        }
        catch
        {
            // 同上。
        }
    }

    private GodotObject? FindSlot(string slotName)
    {
        var skeleton = _skeleton?.BoundObject;
        if (skeleton == null || !GodotObject.IsInstanceValid(skeleton) || !skeleton.HasMethod("find_slot"))
            return null;

        try
        {
            var slotVar = skeleton.Call("find_slot", slotName);
            return slotVar.VariantType == Variant.Type.Object ? slotVar.AsGodotObject() : null;
        }
        catch
        {
            return null;
        }
    }
}
