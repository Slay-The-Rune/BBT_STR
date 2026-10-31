using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Combat;

/// <summary>
/// 弩手红圈。跟着灵魂，但拿不稳：急停、急转会甩过甚至抖一下。
/// 进度越深，圈越红、闪得越密。射出的箭落在圈心，不一定正中灵魂。
/// </summary>
internal sealed class DanmakuRubyRaiderAim : IDisposable
{
    private const int Segments = 28;

    private readonly Line2D _ring;

    private readonly float _wobblePhase;

    private Vector2 _aim;

    private Vector2 _drawn;

    private Vector2 _lastSoul;

    private Vector2 _lastVelocity;

    private Vector2 _kick;

    private float _time;

    private float _jitter;

    private bool _hasAim;

    /// <summary>红圈中心。含滞后、甩偏和抖动，箭插在这里。</summary>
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
            Width = 2.6f,
            DefaultColor = new Color(1f, 0.32f, 0.28f, 0.62f),
            Antialiased = true,
            Closed = true,
            Points = CirclePoints(32f),
        };
        parent.AddChildSafely(ring);
        return new DanmakuRubyRaiderAim(ring, (float)GD.RandRange(0d, Mathf.Tau));
    }

    internal void Tick(Vector2 soulCenter, float delta, float progress)
    {
        delta = Mathf.Max(delta, 0.0001f);
        if (!_hasAim)
        {
            _aim = soulCenter;
            _lastSoul = soulCenter;
            _hasAim = true;
        }

        var velocity = (soulCenter - _lastSoul) / delta;
        var speed = velocity.Length();
        var previousSpeed = _lastVelocity.Length();
        if (speed > 90f && previousSpeed > 70f)
        {
            var turn = Mathf.Abs(Mathf.AngleDifference(velocity.Angle(), _lastVelocity.Angle()));
            if (turn > 0.5f)
            {
                _kick += (_lastVelocity - velocity) * 0.055f;
                _jitter = Mathf.Max(_jitter, 0.12f + progress * 0.08f);
            }
        }
        else if (speed > 240f && previousSpeed < 50f)
        {
            _kick += velocity * 0.04f;
            _jitter = Mathf.Max(_jitter, 0.1f);
        }

        _lastSoul = soulCenter;
        _lastVelocity = velocity;

        var follow = Mathf.Lerp(8f, 14f, progress);
        var blend = 1f - Mathf.Exp(-follow * delta);
        _aim = _aim.Lerp(soulCenter, blend);
        _kick *= Mathf.Exp(-5.2f * delta);
        _jitter = Mathf.Max(0f, _jitter - delta);

        _time += delta;
        var idle = 1.6f + progress * 3.4f;
        var wobble = new Vector2(
            Mathf.Sin(_time * 17f + _wobblePhase) * idle,
            Mathf.Sin(_time * 23f + _wobblePhase * 1.7f) * idle * 0.8f);
        var shake = Vector2.Zero;
        if (_jitter > 0f)
        {
            var amp = (8f + progress * 14f) * Mathf.Clamp(_jitter / 0.12f, 0f, 1.4f);
            shake = new Vector2(
                (float)GD.RandRange(-amp, amp),
                (float)GD.RandRange(-amp, amp));
        }

        var draw = _aim + _kick + wobble + shake;
        _drawn = draw;
        var radius = Mathf.Lerp(34f, 22f, progress);
        _ring.Position = draw;
        _ring.Points = CirclePoints(radius);

        var pulse = 0.5f + 0.5f * Mathf.Sin(_time * (16f + progress * 30f));
        _ring.DefaultColor = new Color(
            1f,
            0.28f * (1f - progress),
            0.14f * (1f - progress),
            0.45f + 0.55f * Mathf.Lerp(0.35f, 1f, progress) * (0.4f + 0.6f * pulse));
        _ring.Width = Mathf.Lerp(2.4f, 4.4f, progress);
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
