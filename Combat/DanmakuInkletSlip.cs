using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// 单只墨宝俯冲留下的滑溜轨迹。灵魂平时没有惯性；站上轨迹后松手会带着速度滑出去。
/// </summary>
internal static class DanmakuInkletSlip
{
    internal const float LifetimeSeconds = 2f;

    /// <summary>判定半宽。比可见墨迹宽一圈，心正好压上墨迹就会滑。不跟线宽走。</summary>
    internal const float HalfWidthPx = 14f;

    /// <summary>可见墨迹宽度。整条轨迹是一根连续折线，不再每段圆头叠成一串圆。</summary>
    private const float TrailWidthPx = 2.6f;

    /// <summary>墨迹外缘淡光宽度。比判定窄，只托住墨线。</summary>
    private const float TrailGlowWidthPx = 6.5f;

    private static readonly Color TrailInk = new(0.62f, 0.74f, 0.58f, 0.7f);

    private static readonly Color TrailHaze = new(0.3f, 0.9f, 0.42f, 0.22f);

    private const float MinStepPx = 10f;

    private const float AccelPxPerSecSq = 2800f;

    private const float CoastDecelPxPerSecSq = 110f;

    private static readonly List<Segment> Segments = [];

    private static readonly Dictionary<DanmakuSoul, Vector2> VelocityBySoul = [];

    private static Node2D? _host;

    private static Line2D? _trail;

    private static Line2D? _haze;

    private static Vector2? _last;

    private static bool _active;

    internal static bool IsActive => _active;

    internal static void Begin(Node parent)
    {
        Clear();
        _active = true;
        _host = new Node2D
        {
            Name = "InkletSlip",
            ZIndex = 3,
        };
        parent.AddChildSafely(_host);
        _haze = MakeRibbon(TrailGlowWidthPx, TrailHaze);
        _trail = MakeRibbon(TrailWidthPx, TrailInk);
    }

    internal static void Clear()
    {
        _active = false;
        _last = null;
        Segments.Clear();
        VelocityBySoul.Clear();
        if (_host != null && GodotObject.IsInstanceValid(_host))
            _host.QueueFree();
        _host = null;
        _trail = null;
        _haze = null;
    }

    internal static void AddPoint(Vector2 fieldPoint)
    {
        if (!_active || _host == null || !GodotObject.IsInstanceValid(_host))
            return;

        if (_last is { } previous && previous.DistanceTo(fieldPoint) < MinStepPx)
            return;

        if (_last is { } from)
        {
            Segments.Add(new Segment(from, fieldPoint));
            RebuildTrail();
        }

        _last = fieldPoint;
    }

    internal static void Tick(float delta)
    {
        if (!_active)
            return;

        var expired = false;
        for (var i = Segments.Count - 1; i >= 0; i--)
        {
            var segment = Segments[i];
            segment.Age += delta;
            if (segment.Age < LifetimeSeconds)
                continue;

            Segments.RemoveAt(i);
            expired = true;
        }

        if (expired || Segments.Count > 0)
            RebuildTrail();
    }

    /// <summary>最新一段轨迹还要多久才满 2 秒。</summary>
    internal static float SecondsUntilClear()
    {
        var remain = 0f;
        foreach (var segment in Segments)
            remain = Mathf.Max(remain, LifetimeSeconds - segment.Age);
        return remain;
    }

    /// <summary>
    /// 只有心压在轨迹上时才接管。按住方向会较快跟上，松手按恒定减速度滑行；
    /// 离开轨迹立刻丢掉速度，回到原本的无惯性。
    /// </summary>
    internal static bool TryMove(DanmakuSoul soul, float speedPxPerSec, float delta)
    {
        if (!_active || delta <= 0f || soul.ScriptedMotion || !GodotObject.IsInstanceValid(soul.Node))
            return false;

        var global = soul.GetGlobalHitboxCenter();
        var field = DanmakuCoordBridge.TryGlobalToBulletField(global);
        if (field is not { } at || !Contains(at))
        {
            VelocityBySoul.Remove(soul);
            return false;
        }

        VelocityBySoul.TryGetValue(soul, out var velocity);
        var direction = DanmakuInput.ReadMoveDirection();
        var desired = direction == Vector2.Zero
            ? Vector2.Zero
            : direction.Normalized() * speedPxPerSec;
        if (desired == Vector2.Zero)
        {
            var speed = velocity.Length();
            if (speed < 8f)
                velocity = Vector2.Zero;
            else
                velocity *= Mathf.Max(0f, speed - CoastDecelPxPerSecSq * delta) / speed;
        }
        else
        {
            velocity = velocity.MoveToward(desired, AccelPxPerSecSq * delta);
        }

        var nextGlobal = DanmakuCoordBridge.TryBulletFieldToGlobal(at + velocity * delta);
        if (nextGlobal is not { } destination)
        {
            VelocityBySoul[soul] = velocity;
            return false;
        }

        soul.SetGlobalHitboxCenter(destination);
        soul.ClampIntoPlayable();
        var landed = DanmakuCoordBridge.TryGlobalToBulletField(soul.GetGlobalHitboxCenter());
        if (landed is { } clamped)
        {
            var applied = clamped - at;
            var wanted = velocity * delta;
            if (Mathf.Abs(wanted.X) > 0.35f && Mathf.Abs(applied.X) < Mathf.Abs(wanted.X) * 0.4f)
                velocity.X = 0f;
            if (Mathf.Abs(wanted.Y) > 0.35f && Mathf.Abs(applied.Y) < Mathf.Abs(wanted.Y) * 0.4f)
                velocity.Y = 0f;
        }

        VelocityBySoul[soul] = velocity;
        return true;
    }

    private static bool Contains(Vector2 point)
    {
        foreach (var segment in Segments)
        {
            if (DistanceToSegment(point, segment.A, segment.B) <= HalfWidthPx)
                return true;
        }

        return false;
    }

    private static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b)
    {
        var span = b - a;
        var lengthSquared = span.LengthSquared();
        if (lengthSquared < 0.01f)
            return point.DistanceTo(a);

        var t = Mathf.Clamp((point - a).Dot(span) / lengthSquared, 0f, 1f);
        return point.DistanceTo(a + span * t);
    }

    private static void RebuildTrail()
    {
        if (_trail == null || _haze == null
            || !GodotObject.IsInstanceValid(_trail)
            || !GodotObject.IsInstanceValid(_haze))
            return;

        _trail.ClearPoints();
        _haze.ClearPoints();
        if (Segments.Count == 0)
            return;

        var count = Segments.Count + 1;
        var ages = new float[count];
        _haze.AddPoint(Segments[0].A);
        _trail.AddPoint(Segments[0].A);
        ages[0] = Segments[0].Age;
        for (var i = 0; i < Segments.Count; i++)
        {
            _haze.AddPoint(Segments[i].B);
            _trail.AddPoint(Segments[i].B);
            ages[i + 1] = Segments[i].Age;
        }

        var fade = FadeGradient(ages);
        _haze.Gradient = fade;
        _trail.Gradient = fade;
    }

    private static Gradient FadeGradient(float[] ages)
    {
        var count = ages.Length;
        var offsets = new float[count];
        var colors = new Color[count];
        var last = Mathf.Max(1, count - 1);
        for (var i = 0; i < count; i++)
        {
            offsets[i] = i / (float)last;
            var life = Mathf.Clamp(1f - ages[i] / LifetimeSeconds, 0f, 1f);
            colors[i] = new Color(1f, 1f, 1f, life * life);
        }

        return new Gradient
        {
            Offsets = offsets,
            Colors = colors,
        };
    }

    private static Line2D MakeRibbon(float width, Color color)
    {
        var line = new Line2D
        {
            Width = width,
            DefaultColor = color,
            JointMode = Line2D.LineJointMode.Round,
            BeginCapMode = Line2D.LineCapMode.None,
            EndCapMode = Line2D.LineCapMode.None,
            Antialiased = true,
            WidthCurve = TrailTaper(),
        };
        _host!.AddChildSafely(line);
        return line;
    }

    /// <summary>尾细头满。折线本身连续，拐角不会再冒出一颗圆。</summary>
    private static Curve TrailTaper()
    {
        var curve = new Curve();
        curve.AddPoint(new Vector2(0f, 0.22f));
        curve.AddPoint(new Vector2(1f, 1f));
        return curve;
    }

    private sealed class Segment(Vector2 a, Vector2 b)
    {
        internal Vector2 A { get; } = a;

        internal Vector2 B { get; } = b;

        internal float Age { get; set; }
    }
}
