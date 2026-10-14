using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// 单只墨宝俯冲留下的滑溜轨迹。灵魂平时没有惯性；站上轨迹后松手会带着速度滑出去。
/// </summary>
internal static class DanmakuInkletSlip
{
    internal const float LifetimeSeconds = 2f;

    /// <summary>判定半宽。比可见墨迹略宽一圈，心正好压上墨迹就会滑。</summary>
    internal const float HalfWidthPx = 14f;

    private const float MinStepPx = 10f;

    private const float AccelPxPerSecSq = 2800f;

    private const float CoastDecelPxPerSecSq = 110f;

    private static readonly List<Segment> Segments = [];

    private static readonly Dictionary<DanmakuSoul, Vector2> VelocityBySoul = [];

    private static Node2D? _host;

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
    }

    internal static void AddPoint(Vector2 fieldPoint)
    {
        if (!_active || _host == null || !GodotObject.IsInstanceValid(_host))
            return;

        if (_last is { } previous && previous.DistanceTo(fieldPoint) < MinStepPx)
            return;

        if (_last is { } from)
            Segments.Add(CreateSegment(from, fieldPoint));

        _last = fieldPoint;
    }

    internal static void Tick(float delta)
    {
        if (!_active)
            return;

        for (var i = Segments.Count - 1; i >= 0; i--)
        {
            var segment = Segments[i];
            segment.Age += delta;
            var alpha = Mathf.Clamp(1f - segment.Age / LifetimeSeconds, 0f, 1f);
            if (GodotObject.IsInstanceValid(segment.Line))
                segment.Line.Modulate = new Color(1f, 1f, 1f, alpha);
            if (GodotObject.IsInstanceValid(segment.Glow))
                segment.Glow.Modulate = new Color(1f, 1f, 1f, alpha * 0.85f);

            if (segment.Age < LifetimeSeconds)
                continue;

            if (GodotObject.IsInstanceValid(segment.Line))
                segment.Line.QueueFree();
            if (GodotObject.IsInstanceValid(segment.Glow))
                segment.Glow.QueueFree();
            Segments.RemoveAt(i);
        }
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

    private static Segment CreateSegment(Vector2 a, Vector2 b)
    {
        var glow = MakeLine(a, b, 18f, new Color(0.5f, 0.58f, 0.5f, 0.2f));
        var line = MakeLine(a, b, 5f, new Color(0.58f, 0.66f, 0.56f, 0.4f));
        return new Segment(a, b, line, glow);
    }

    private static Line2D MakeLine(Vector2 a, Vector2 b, float width, Color color)
    {
        var line = new Line2D
        {
            Width = width,
            DefaultColor = color,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
            Antialiased = true,
        };
        line.AddPoint(a);
        line.AddPoint(b);
        _host!.AddChildSafely(line);
        return line;
    }

    private sealed class Segment(Vector2 a, Vector2 b, Line2D line, Line2D glow)
    {
        internal Vector2 A { get; } = a;

        internal Vector2 B { get; } = b;

        internal Line2D Line { get; } = line;

        internal Line2D Glow { get; } = glow;

        internal float Age { get; set; }
    }
}
