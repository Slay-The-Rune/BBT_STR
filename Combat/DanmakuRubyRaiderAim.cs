using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Combat;

/// <summary>弩手瞄准圈：跟着灵魂，但会滞后、过头，并越瞄越抖、越红。</summary>
internal sealed class DanmakuRubyRaiderAim : IDisposable
{
    private const int Segments = 28;

    private readonly Line2D _ring;

    private readonly float _wobblePhase;

    private Vector2 _aim;

    private Vector2 _drawn;

    private Vector2 _velocity;

    private float _time;

    private bool _hasAim;

    /// <summary>红圈中心，含滞后和抖动，射箭落在这里。</summary>
    internal Vector2 Point => _hasAim ? _drawn : _aim;

    private DanmakuRubyRaiderAim(Line2D ring, float wobblePhase)
    {
        _ring = ring;
        _wobblePhase = wobblePhase;
    }

    internal static DanmakuRubyRaiderAim? TryCreate(Control parent)
    {
        if (!GodotObject.IsInstanceValid(parent))
            return null;

        var ring = new Line2D
        {
            Name = "RubyRaiderAim",
            ZIndex = 3,
            Width = 2.5f,
            DefaultColor = new Color(1f, 0.35f, 0.35f, 0.55f),
            Antialiased = true,
            Closed = true,
            Points = CirclePoints(18f),
        };
        parent.AddChildSafely(ring);
        return new DanmakuRubyRaiderAim(ring, (float)GD.RandRange(0d, Mathf.Tau));
    }

    internal void Tick(Vector2 soulCenter, float delta, float progress)
    {
        if (!_hasAim)
        {
            _aim = soulCenter;
            _hasAim = true;
        }

        var error = soulCenter - _aim;
        _velocity += error * 30f * delta;
        _velocity *= Mathf.Exp(-3.1f * delta);
        _aim += _velocity * delta;

        _time += delta;
        var wobble = (0.6f + progress * 2.4f) * Mathf.Sin(_time * 46f + _wobblePhase);
        var draw = _aim + new Vector2(wobble, Mathf.Sin(_time * 33f + _wobblePhase) * wobble * 0.65f);
        _drawn = draw;
        var radius = Mathf.Lerp(20f, 14f, progress);
        _ring.Position = draw;
        _ring.Points = CirclePoints(radius);

        var pulse = 0.5f + 0.5f * Mathf.Sin(_time * 30f);
        var deep = Mathf.Lerp(0.25f, 1f, progress);
        _ring.DefaultColor = new Color(
            1f,
            0.28f * (1f - deep),
            0.18f * (1f - deep),
            0.4f + 0.6f * deep * (0.45f + 0.55f * pulse));
        _ring.Width = Mathf.Lerp(2.2f, 3.4f, deep);
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(_ring))
            _ring.QueueFree();
    }

    private static Vector2[] CirclePoints(float radius)
    {
        var points = new Vector2[Segments];
        for (var i = 0; i < Segments; i++)
        {
            var angle = i / (float)Segments * Mathf.Tau;
            points[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }

        return points;
    }
}
