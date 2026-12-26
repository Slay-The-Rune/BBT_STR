using Godot;

internal static class SutraRoute
{
    internal const float First = 2.70f, Clear = 18.30f;
    private static Vector2 Arc(float t)
    {
        float angle = Mathf.Pi * .5f - 1.442f * Math.Max(0, t - .47f);
        float radius = 60 * Mathf.Clamp((t - .17f) / .30f, 0, 1);
        return Vector2.FromAngle(angle) * radius;
    }

    internal static Vector2 Position(float time)
    {
        if (time <= 15.4f) return Arc(time - First);
        var stop = Arc(15.4f - First);
        var spot = Arc(15.4f - .52f - First);
        return stop.Lerp(spot, Mathf.Clamp((time - 16.03f) / .39f, 0, 1))
            .Lerp(Vector2.Zero, Mathf.Clamp((time - 17.12f) / .66f, 0, 1));
    }

    // Only the delayed reader waits for the first brush. Leave room for one
    // full 30 Hz movement step and a frame of input latency.
    internal static Key[] Steer(float time, Vector2 position, bool delayed)
    {
        if (delayed && time < First + .70f) return [];
        var delta = Position(time + .12f) - position;
        var x = Mathf.Abs(delta.X);
        var y = Mathf.Abs(delta.Y);
        var horizontal = delta.X > 0 ? Key.Right : Key.Left;
        var vertical = delta.Y > 0 ? Key.Down : Key.Up;
        if (Mathf.Max(x, y) < 13.5f) return [];
        if (x > y * 2.4f) return [horizontal];
        if (y > x * 2.4f) return [vertical];
        return [horizontal, vertical];
    }
}
