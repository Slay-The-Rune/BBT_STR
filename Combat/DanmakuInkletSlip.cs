using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// 单只墨宝俯冲留下的滑溜轨迹。灵魂平时没有惯性；轨迹上加速和松手都会滑。
/// </summary>
internal static class DanmakuInkletSlip
{
    internal const float LifetimeSeconds = 2f;

    internal const float HalfWidthPx = 13f;

    private const float MinStepPx = 12f;

    private const float AccelPxPerSecSq = 1500f;

    private const float CoastDragPerSec = 1.45f;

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
    /// 轨迹生效时接管移动。在轨迹上有惯性；离开轨迹立刻回到原本的无惯性。
    /// </summary>
    internal static bool TryMove(DanmakuSoul soul, float speedPxPerSec, float delta)
    {
        if (!_active || soul.ScriptedMotion || !GodotObject.IsInstanceValid(soul.Node))
            return false;

        var onTrail = Contains(soul.GetHitbox().GetCenter());
        var direction = DanmakuInput.ReadMoveDirection();
        if (!onTrail)
        {
            VelocityBySoul.Remove(soul);
            if (direction != Vector2.Zero)
                soul.Node.Position += direction.Normalized() * speedPxPerSec * delta;
            soul.ClampIntoPlayable();
            return true;
        }

        VelocityBySoul.TryGetValue(soul, out var velocity);
        var desired = direction == Vector2.Zero
            ? Vector2.Zero
            : direction.Normalized() * speedPxPerSec;
        velocity = desired == Vector2.Zero
            ? velocity * Mathf.Exp(-CoastDragPerSec * delta)
            : velocity.MoveToward(desired, AccelPxPerSecSq * delta);

        if (desired == Vector2.Zero && velocity.LengthSquared() < 9f)
            velocity = Vector2.Zero;

        VelocityBySoul[soul] = velocity;
        soul.Node.Position += velocity * delta;
        soul.ClampIntoPlayable();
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
        var glow = MakeLine(a, b, HalfWidthPx * 3.6f, new Color(0.12f, 0.72f, 0.24f, 1f));
        var line = MakeLine(a, b, HalfWidthPx * 1.45f, new Color(0.62f, 1f, 0.58f, 1f));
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
