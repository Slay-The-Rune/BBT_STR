using Godot;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace BBT_STR.Combat;

/// <summary>从原版 attack 动画取触手的根和尖端，将两者对准本体与活动框边。</summary>
internal sealed class DanmakuVantomSpinWhip : IDisposable
{
    private readonly Control _root;
    private readonly NCreatureVisuals? _visuals;
    private readonly float _transverseScale;
    private Vector2 _base;
    private Vector2 _tip;
    private float _opacity;

    internal DanmakuVantomSpinWhip(Control parent, float transverseScale = 1.15f)
    {
        _transverseScale = transverseScale;
        _root = new Control
        {
            Name = "VantomSpinWhip",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 18,
            Modulate = Colors.Transparent,
        };
        parent.AddChild(_root);
        _visuals = DanmakuVantomLanceBullet.AttachStandaloneWhip(
            _root, new Vector2(DanmakuVantomLanceBullet.VisualWidthPx, 480f),
            fromTop: false, alignToSpear: false);
        if (_visuals?.GetNodeOrNull<Node>("%Visuals") is { } spine && spine.HasSignal("world_transforms_changed"))
            spine.Connect("world_transforms_changed", Callable.From<GodotObject>(_ => AlignWhip()));
    }

    internal void StartSwing(float seconds)
    {
        if (_visuals != null)
            DanmakuVantomLanceBullet.TryPlayStandaloneAttack(_visuals, seconds);
    }

    internal void Aim(Vector2 root, Vector2 tip, float opacity)
    {
        _base = root;
        _tip = tip;
        _opacity = opacity;
        AlignWhip();
    }

    private void AlignWhip()
    {
        if (_visuals?.SpineBody is not { } spine || !_root.IsInsideTree())
            return;

        // whip_base 是网格的根，spray_particle_attach 跟随甩动中实际的尖端。
        if (spine.GetGlobalBoneTransform("whip_base") is not { } baseBone
            || spine.GetGlobalBoneTransform("spray_particle_attach") is not { } tipBone)
            return;
        var nativeBase = _visuals.ToLocal(baseBone.Origin);
        var nativeTip = _visuals.ToLocal(tipBone.Origin);
        var source = nativeTip - nativeBase;
        var target = _tip - _base;
        if (!source.IsFinite() || source.LengthSquared() < 4f || target.LengthSquared() < 16f || _opacity <= 0f)
        {
            _root.Modulate = Colors.Transparent;
            return;
        }

        var direction = source.Normalized();
        var aim = target.Normalized();
        var nativePose = new Transform2D(direction, new Vector2(-direction.Y, direction.X), nativeBase);
        var anchoredPose = new Transform2D(target / source.Length(), new Vector2(-aim.Y, aim.X) * _transverseScale, _base);
        _visuals.Transform = anchoredPose * nativePose.AffineInverse();
        _root.Modulate = Colors.White with { A = _opacity };
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(_root))
            _root.QueueFree();
    }
}
