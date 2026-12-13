using Godot;

namespace BBT_STR.Combat.Patterns;

internal static class DanmakuBowlbugCharge
{
    internal const int Dashes = 3;
    internal const float Radius = 26f;
    internal const float CardRadius = 17f;
    internal const float OrbitRadius = 65f;
    internal const float OrbitSpeed = 2.65f;

    internal static Vector2 Orbit(Vector2 center, int index, int count, float time) =>
        center + Vector2.FromAngle(time * OrbitSpeed + Mathf.Tau * index / count - 2.82f) * OrbitRadius;

    // Earliest intersection in relative motion, including passes that cross the entire
    // target between consecutive frames. A negative value means no collision.
    internal static float Contact(Vector2 start, Vector2 end, Vector2 oldCenter, Vector2 center, float targetRadius)
    {
        var from = start - oldCenter;
        var step = end - center - from;
        var c = from.LengthSquared() - Mathf.Pow(Radius + targetRadius, 2);
        if (c <= 0)
            return 0;
        var a = step.LengthSquared();
        var b = from.Dot(step);
        var d = b * b - a * c;
        if (a < 0.00001f || b >= 0 || d < 0)
            return -1;
        var t = (-b - Mathf.Sqrt(d)) / a;
        return t <= 1 ? t : -1;
    }

    internal static Vector2 Throw(Vector2 impact, float t) =>
        impact + new Vector2(-865f * t, 1150f * t * t);

    internal static Vector2 FrameShift(float t) => new(-172 * t, 1330 * t * t);
    internal static float FrameAngle(float t) => -1.12f * t;

    // Find the wall on this actual row, including a notch left by last turn's bite.
    internal static float LeftWall(Vector2[]? polygon, float y)
    {
        if (polygon == null)
            return 0;
        var left = float.PositiveInfinity;
        for (var i = 0; i < polygon.Length; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Length];
            if ((a.Y > y) == (b.Y > y))
                continue;
            left = Mathf.Min(left, Mathf.Lerp(a.X, b.X, (y - a.Y) / (b.Y - a.Y)));
        }
        return float.IsFinite(left) ? left : 0;
    }
}
