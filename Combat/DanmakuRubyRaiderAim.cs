using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Combat;

/// <summary>
/// 弩手的瞄准镜：外圈、内圈和四道刻度，跟着灵魂但拿不稳。
/// 镜心挂在一根弹簧上追灵魂，急转只给弹簧一下冲量，会冲过头再晃回来；抖动是平滑噪声，不逐帧乱跳。
/// 出现时从大收进来，越瞄越收紧、越红，发射时缩一下再炸开淡掉。
/// </summary>
internal sealed class DanmakuRubyRaiderAim : IDisposable
{
    private const int Segments = 40;

    private const float IntroSeconds = 0.24f;

    private const float ReleaseSeconds = 0.2f;

    /// <summary>追灵魂的弹簧。刚开始松、稍过冲，越到后面越紧。</summary>
    private const float StiffnessStart = 60f;

    private const float StiffnessEnd = 150f;

    private const float DampingRatio = 0.62f;

    /// <summary>甩偏用的另一根更软的弹簧，冲量打在这里，会荡一两下再停。</summary>
    private const float KickStiffness = 95f;

    private const float KickDamping = 7.5f;

    private const float NoiseRate = 22f;

    private readonly Control _root;

    private readonly Line2D _outer;

    private readonly Line2D _inner;

    private readonly Line2D[] _ticks;

    private readonly float _phase;

    private Vector2 _aim;

    private Vector2 _aimVelocity;

    private Vector2 _drawn;

    private Vector2 _lastSoul;

    private Vector2 _lastSoulVelocity;

    private Vector2 _kick;

    private Vector2 _kickVelocity;

    private Vector2 _noise;

    private Vector2 _noiseTarget;

    private float _noiseClock;

    private float _time;

    private float _jitter;

    private float _spin;

    private bool _hasAim;

    private bool _released;

    /// <summary>镜心。含滞后、甩偏和抖动，箭尖落在这里。</summary>
    internal Vector2 Point => _hasAim ? _drawn : _aim;

    private DanmakuRubyRaiderAim(Control root, Line2D outer, Line2D inner, Line2D[] ticks, float phase)
    {
        _root = root;
        _outer = outer;
        _inner = inner;
        _ticks = ticks;
        _phase = phase;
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
            Modulate = Colors.White with { A = 0f },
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
        if (_released || !GodotObject.IsInstanceValid(_root))
            return;

        delta = Mathf.Clamp(delta, 0.0001f, 1f / 20f);
        if (!_hasAim)
        {
            _aim = soulCenter;
            _lastSoul = soulCenter;
            _hasAim = true;
        }

        TrackTurns(soulCenter, delta, progress);
        FollowSoul(soulCenter, delta, progress);
        StepKick(delta);
        StepNoise(delta, progress);
        _time += delta;

        var intro = EaseOutBack(Mathf.Clamp(_time / IntroSeconds, 0f, 1f));
        var fadeIn = Mathf.Clamp(_time / (IntroSeconds * 0.7f), 0f, 1f);
        var deep = Mathf.SmoothStep(0f, 1f, progress);

        var sway = 1.6f + deep * 3.4f;
        var wobble = new Vector2(
            Mathf.Sin(_time * 5.3f + _phase) + 0.45f * Mathf.Sin(_time * 11.7f + _phase * 2.1f),
            Mathf.Sin(_time * 6.9f + _phase * 1.4f) + 0.4f * Mathf.Sin(_time * 13.1f + _phase * 0.6f)) * sway;

        var shakeAmp = (5f + deep * 8f) * Mathf.Clamp(_jitter / 0.16f, 0f, 1.3f) + deep * deep * 1.4f;
        _drawn = _aim + _kick + wobble + _noise * shakeAmp;
        _root.Position = _drawn;

        // 身体跟着甩偏和自身速度微微歪，不是一个固定频率在摆。
        var lean = Mathf.Clamp((_kickVelocity.X + _aimVelocity.X * 0.25f) * 0.0009f, -0.22f, 0.22f);
        _root.Rotation = lean + Mathf.Sin(_time * 3.1f + _phase) * (0.02f + deep * 0.03f);

        // 越瞄越收：开头宽松，临发前收到最紧，最后 15% 再快速咬合一下。
        var squeeze = Mathf.Lerp(1.12f, 0.86f, deep) - 0.06f * Mathf.SmoothStep(0.85f, 1f, progress);
        var scale = Mathf.Lerp(1.9f, 1f, intro) * squeeze;
        _root.Scale = Vector2.One * scale;
        _root.Modulate = Colors.White with { A = fadeIn };

        var breathRate = Mathf.Lerp(3f, 9f, deep);
        var breath = 0.5f + 0.5f * Mathf.Sin(_time * breathRate + _phase);
        var color = AimColor(deep, breath);

        var outerRadius = 30f + breath * (0.8f + deep * 1.4f);
        _outer.Points = CirclePoints(outerRadius);
        _outer.DefaultColor = color;
        _outer.Width = (2f + deep * 1f) / Mathf.Max(scale, 0.5f);
        _inner.Points = CirclePoints(10.5f + breath * 0.5f - deep * 1.5f);
        _inner.DefaultColor = color with { A = color.A * 0.85f };
        _inner.Width = 1.6f / Mathf.Max(scale, 0.5f);

        // 刻度：慢慢转半圈后对正十字，同时往圈里收。
        _spin = Mathf.Lerp(Mathf.Pi * 0.25f, 0f, Mathf.SmoothStep(0f, 0.9f, progress));
        var tickInner = outerRadius + Mathf.Lerp(7f, 2.5f, deep);
        var tickOuter = tickInner + 6f + deep * 4f;
        for (var i = 0; i < _ticks.Length; i++)
        {
            var angle = i * Mathf.Pi * 0.5f + _spin + Mathf.Sin(_time * 4.3f + i * 1.7f) * 0.05f * (1f - deep);
            var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            _ticks[i].Points = [dir * tickInner, dir * tickOuter];
            _ticks[i].DefaultColor = color;
            _ticks[i].Width = (2f + deep * 0.6f) / Mathf.Max(scale, 0.5f);
        }
    }

    /// <summary>出箭：镜子猛收一下、闪白，再往外炸开淡掉，之后自己释放。</summary>
    internal void Release()
    {
        if (_released || !GodotObject.IsInstanceValid(_root))
            return;

        _released = true;
        var root = _root;
        var baseScale = root.Scale;
        var hot = new Color(1f, 0.92f, 0.86f, 1f);
        _outer.DefaultColor = hot;
        _inner.DefaultColor = hot;
        foreach (var tick in _ticks)
            tick.DefaultColor = hot;

        var tween = root.CreateTween();
        tween.SetIgnoreTimeScale(true);
        tween.TweenProperty(root, "scale", baseScale * 0.72f, ReleaseSeconds * 0.25f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(root, "scale", baseScale * 1.55f, ReleaseSeconds * 0.75f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween.Parallel()
            .TweenProperty(root, "modulate:a", 0f, ReleaseSeconds * 0.75f)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.In);
        tween.TweenCallback(Callable.From(() =>
        {
            if (GodotObject.IsInstanceValid(root))
                root.QueueFree();
        }));
    }

    public void Dispose()
    {
        if (_released)
            return;

        _released = true;
        if (GodotObject.IsInstanceValid(_root))
            _root.QueueFree();
    }

    /// <summary>急转、急起步给甩偏弹簧一下冲量，并叠一段会自己衰减的抖。</summary>
    private void TrackTurns(Vector2 soulCenter, float delta, float progress)
    {
        var velocity = (soulCenter - _lastSoul) / delta;
        var speed = velocity.Length();
        var previousSpeed = _lastSoulVelocity.Length();
        if (speed > 80f && previousSpeed > 60f)
        {
            var turn = Mathf.Abs(Mathf.AngleDifference(velocity.Angle(), _lastSoulVelocity.Angle()));
            if (turn > 0.45f)
            {
                _kickVelocity += (_lastSoulVelocity - velocity) * 0.55f;
                _jitter = Mathf.Max(_jitter, 0.16f + progress * 0.1f);
            }
        }
        else if (speed > 220f && previousSpeed < 40f)
        {
            _kickVelocity -= velocity * 0.35f;
            _jitter = Mathf.Max(_jitter, 0.1f);
        }

        _lastSoul = soulCenter;
        _lastSoulVelocity = _lastSoulVelocity.Lerp(velocity, 1f - Mathf.Exp(-30f * delta));
        _jitter = Mathf.Max(0f, _jitter - delta);
    }

    private void FollowSoul(Vector2 soulCenter, float delta, float progress)
    {
        var k = Mathf.Lerp(StiffnessStart, StiffnessEnd, progress);
        var c = 2f * DampingRatio * Mathf.Sqrt(k);
        var accel = (soulCenter - _aim) * k - _aimVelocity * c;
        _aimVelocity += accel * delta;
        _aim += _aimVelocity * delta;
    }

    private void StepKick(float delta)
    {
        var accel = -_kick * KickStiffness - _kickVelocity * KickDamping;
        _kickVelocity += accel * delta;
        _kick += _kickVelocity * delta;
    }

    /// <summary>手抖：每 1/<see cref="NoiseRate"/> 秒换一个目标点，中间平滑过去，不是每帧瞬移。</summary>
    private void StepNoise(float delta, float progress)
    {
        _noiseClock += delta;
        var period = 1f / Mathf.Lerp(NoiseRate * 0.6f, NoiseRate, progress);
        if (_noiseClock >= period)
        {
            _noiseClock -= period;
            _noiseTarget = new Vector2((float)GD.RandRange(-1d, 1d), (float)GD.RandRange(-1d, 1d));
        }

        _noise = _noise.Lerp(_noiseTarget, 1f - Mathf.Exp(-28f * delta));
    }

    private static Color AimColor(float deep, float breath)
    {
        var g = Mathf.Lerp(0.46f, 0.04f, deep) + 0.1f * breath * (1f - deep);
        var b = Mathf.Lerp(0.32f, 0.04f, deep);
        var a = Mathf.Lerp(0.6f, 0.95f, deep) * (0.82f + 0.18f * breath);
        return new Color(1f, g, b, a);
    }

    private static float EaseOutBack(float t)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        var u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }

    private static Line2D Ring(string name) =>
        new()
        {
            Name = name,
            Closed = true,
            Antialiased = true,
            Width = 2f,
            JointMode = Line2D.LineJointMode.Round,
            DefaultColor = new Color(1f, 0.35f, 0.28f, 0.7f),
        };

    private static Line2D TickMark(string name) =>
        new()
        {
            Name = name,
            Antialiased = true,
            Width = 2f,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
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
