using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace BBT_STR.Combat;

/// <summary>
/// <c>id=59</c> 同款 <c>whip_v2</c>：从框外竖直向上抽打战斗框右下角（不走弹判定）。
/// </summary>
internal sealed class DanmakuVantomCornerWhipHost : IDisposable
{
    internal const float TelegraphSeconds = 0.26f;

    internal const float ExtendSeconds = 0.48f;

    internal const float HoldSeconds = 0.2f;

    internal const float RetractSeconds = 0.34f;

    private readonly Control _root;

    private readonly Vector2 _startOrigin;

    private readonly Vector2 _stabbedOrigin;

    private NCreatureVisuals? _visuals;

    private ColorRect? _fallback;

    private bool _attackStarted;

    private bool _disposed;

    internal DanmakuVantomCornerWhipHost(DanmakuArena arena)
        : this(arena.Node, RightCorner(arena), Mathf.Max(420f, arena.Node.Size.Y + DanmakuVantomLanceBullet.OffscreenPadPx))
    {
    }

    private DanmakuVantomCornerWhipHost(Control parent, Vector2 corner, float length)
        : this(parent, corner + Vector2.Down * length, corner + Vector2.Down * 6f, length, 0f, "VantomCornerWhip")
    {
    }

    internal static DanmakuVantomCornerWhipHost CreateInkSweep(Control parent, Vector2 startTip, Vector2 lastContact) =>
        new(parent, startTip, lastContact, startTip.DistanceTo(lastContact), -Mathf.Pi * 0.5f, "VantomInkSweep");

    private DanmakuVantomCornerWhipHost(
        Control parent, Vector2 start, Vector2 end, float length, float rotation, string name)
    {
        _startOrigin = start;
        _stabbedOrigin = end;

        var size = new Vector2(DanmakuVantomLanceBullet.VisualWidthPx, length + 80f);
        _root = new Control
        {
            Name = name,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = size,
            PivotOffset = new Vector2(size.X * 0.5f, 0f),
            Rotation = rotation,
            ZIndex = 18,
        };
        parent.AddChildSafely(_root);
        PlaceOrigin(_startOrigin);

        _visuals = DanmakuVantomLanceBullet.AttachStandaloneWhip(_root, size, fromTop: false);
        if (_visuals == null)
        {
            _fallback = new ColorRect
            {
                Name = "FallbackWhip",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Color = new Color(0.02f, 0.02f, 0.03f, 1f),
                Size = new Vector2(22f, size.Y),
                Position = new Vector2((size.X - 22f) * 0.5f, 0f),
            };
            _root.AddChildSafely(_fallback);
        }

        _root.Modulate = Colors.White with { A = 0f };
    }

    private static Vector2 RightCorner(DanmakuArena arena) =>
        arena.Node.Size - Vector2.Right * (DanmakuArena.FrameBorderWidth * 0.5f);

    internal void SetSweepTip(Vector2 tip, float opacity = 1f)
    {
        TryStartAttack();
        _root.Modulate = Colors.White with { A = opacity };
        PlaceOrigin(tip);
        if (_visuals?.GetNodeOrNull<Node2D>(DanmakuMonsterAnchor.VantomSprayBonePath) is { } bone && bone.IsInsideTree()
            && _root.GetParent() is CanvasItem parent)
        {
            var currentTip = parent.GetGlobalTransformWithCanvas().AffineInverse() * bone.GetGlobalTransformWithCanvas().Origin;
            _root.Position += tip - currentTip;
        }
    }

    internal void SetTelegraph(float t01)
    {
        if (_disposed)
            return;

        _root.Modulate = Colors.White with { A = Mathf.Clamp(t01, 0f, 1f) * 0.45f };
        PlaceOrigin(_startOrigin);
    }

    internal void SetExtend(float t01)
    {
        if (_disposed)
            return;

        TryStartAttack();
        var eased = 1f - Mathf.Pow(1f - Mathf.Clamp(t01, 0f, 1f), 3f);
        _root.Modulate = Colors.White;
        PlaceOrigin(_startOrigin.Lerp(_stabbedOrigin, eased));
    }

    internal void SetRetract(float t01)
    {
        if (_disposed)
            return;

        var t = Mathf.Clamp(t01, 0f, 1f);
        var eased = t * t;
        _root.Modulate = Colors.White with { A = 1f - t };
        PlaceOrigin(_stabbedOrigin.Lerp(_startOrigin, eased));
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (GodotObject.IsInstanceValid(_root))
            _root.QueueFree();
        _visuals = null;
        _fallback = null;
    }

    private void PlaceOrigin(Vector2 origin) =>
        _root.Position = origin - _root.PivotOffset;

    private void TryStartAttack()
    {
        if (_attackStarted || _visuals == null || !GodotObject.IsInstanceValid(_visuals))
            return;

        _attackStarted = DanmakuVantomLanceBullet.TryPlayStandaloneAttack(_visuals);
    }
}
