using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Combat;

/// <summary>
/// 弩手的瞄准镜：外圈、内圈和四道刻度，跟着灵魂但拿不稳。
/// 急转会把整组甩过并抖一下。时间越久红得越深，是呼吸式的闪，不是一圈进度条。
/// </summary>
internal sealed class DanmakuRubyRaiderAim : IDisposable
{
    private const int Segments = 32;

    private readonly Control _root;

    private readonly Line2D _outer;

    private readonly Line2D _inner;

    private readonly Line2D[] _ticks;

    private readonly float _wobblePhase;

    private Vector2 _aim;

    private Vector2 _drawn;

    private Vector2 _lastSoul;

    private Vector2 _lastVelocity;

    private Vector2 _kick;

    private float _time;

    private float _jitter;

    private bool _hasAim;

    /// <summary>镜心。含滞后、甩偏和抖动，箭尖落在这里。</summary>
    internal Vector2 Point => _hasAim ? _drawn : _aim;

    private DanmakuRubyRaiderAim(Control root, Line2D outer, Line2D inner, Line2D[] ticks, float wobblePhase)
    {
        _root = root;
        _outer = outer;
        _inner = inner;
        _ticks = ticks;
        _wobblePhase = wobblePhase;
    }

    internal static DanmakuRubyRaiderAim? TryCreate(Control parent)
    {
        if (!GodotObject.IsInstanceValid(parent))
            return null;

        var root = new Control
        {
            Name = "RubyRaiderAim",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 4,
        };
        var outer = Ring("Outer");
        var inner = Ring("Inner");
        var ticks = new Line2D[4];
        for (var i = 0; i < ticks.Length; i++)
            ticks[i] = TickMark($"Tick{i}");

        root.AddChildSafely(outer);
        root.AddChildSafely(inner);
        foreach (var tick in ticks)
            root.AddChildSafely(tick);

        parent.AddChildSafely(root);
        return new DanmakuRubyRaiderAim(root, outer, inner, ticks, (float)GD.RandRange(0d, Mathf.Tau));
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
        if (speed > 80f && previousSpeed > 60f)
        {
            var turn = Mathf.Abs(Mathf.AngleDifference(velocity.Angle(), _lastVelocity.Angle()));
            if (turn > 0.45f)
            {
                _kick += (_lastVelocity - velocity) * 0.07f;
                _jitter = Mathf.Max(_jitter, 0.16f + progress * 0.1f);
            }
        }
        else if (speed > 220f && previousSpeed < 40f)
        {
            _kick += velocity * 0.05f;
            _jitter = Mathf.Max(_jitter, 0.12f);
        }

        _lastSoul = soulCenter;
        _lastVelocity = velocity;

        var follow = Mathf.Lerp(6.5f, 11f, progress);
        _aim = _aim.Lerp(soulCenter, 1f - Mathf.Exp(-follow * delta));
        _kick *= Mathf.Exp(-4.2f * delta);
        _jitter = Mathf.Max(0f, _jitter - delta);
        _time += delta;

        var sway = 2.2f + progress * 4.6f;
        var wobble = new Vector2(
            Mathf.Sin(_time * 9f + _wobblePhase) * sway,
            Mathf.Sin(_time * 13f + _wobblePhase * 1.6f) * sway * 0.75f);
        var shake = Vector2.Zero;
        if (_jitter > 0f)
        {
            var amp = (6f + progress * 10f) * Mathf.Clamp(_jitter / 0.16f, 0f, 1.3f);
            shake = new Vector2((float)GD.RandRange(-amp, amp), (float)GD.RandRange(-amp, amp));
        }

        var draw = _aim + _kick + wobble + shake;
        _drawn = draw;
        _root.Position = draw;
        _root.Rotation = Mathf.Sin(_time * 7f + _wobblePhase) * (0.04f + progress * 0.05f) + _kick.X * 0.002f;

        var breath = 0.5f + 0.5f * Mathf.Sin(_time * (2.6f + progress * 3.4f));
        var deep = Mathf.SmoothStep(0f, 1f, progress);
        var color = new Color(
            1f,
            0.42f * (1f - deep) + 0.08f * breath * (1f - deep),
            0.28f * (1f - deep),
            0.55f + 0.4f * deep * (0.65f + 0.35f * breath));
        var outerRadius = 30f + breath * (1.2f + deep * 1.6f);
        _outer.Points = CirclePoints(outerRadius);
        _outer.DefaultColor = color;
        _outer.Width = 2.1f + deep * 0.8f;
        _inner.Points = CirclePoints(11f + breath * 0.6f);
        _inner.DefaultColor = color with { A = color.A * 0.85f };
        _inner.Width = 1.6f;

        var tickInner = outerRadius + 4f;
        var tickOuter = tickInner + 7f + deep * 3f;
        for (var i = 0; i < _ticks.Length; i++)
        {
            var angle = i * Mathf.Pi * 0.5f + Mathf.Sin(_time * 5f + i) * 0.06f;
            var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            _ticks[i].Points = [dir * tickInner, dir * tickOuter];
            _ticks[i].DefaultColor = color;
            _ticks[i].Width = 2f;
        }
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(_root))
            _root.QueueFree();
    }

    private static Line2D Ring(string name) =>
        new()
        {
            Name = name,
            Closed = true,
            Antialiased = true,
            Width = 2f,
            DefaultColor = new Color(1f, 0.35f, 0.28f, 0.7f),
        };

    private static Line2D TickMark(string name) =>
        new()
        {
            Name = name,
            Antialiased = true,
            Width = 2f,
            DefaultColor = new Color(1f, 0.35f, 0.28f, 0.7f),
        };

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
