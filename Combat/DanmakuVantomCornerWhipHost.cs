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
    {
        var outer = arena.Node.Size;
        var corner = new Vector2(outer.X - DanmakuArena.FrameBorderWidth * 0.5f, outer.Y);
        var length = Mathf.Max(420f, outer.Y + DanmakuVantomLanceBullet.OffscreenPadPx);
        _stabbedOrigin = corner + new Vector2(0f, 6f);
        _startOrigin = corner + new Vector2(0f, length);

        var size = new Vector2(DanmakuVantomLanceBullet.VisualWidthPx, length + 80f);
        _root = new Control
        {
            Name = "VantomCornerWhip",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = size,
            PivotOffset = new Vector2(size.X * 0.5f, 0f),
            ZIndex = 18,
        };
        arena.Node.AddChildSafely(_root);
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
