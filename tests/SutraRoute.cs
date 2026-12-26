using Godot;

internal static class SutraRoute
{
    // Only the delayed reader waits for the first brush. Both leave the page before the hands close.
    internal const float Clear = 14.14f;

    internal static Vector2 Position(float time)
    {
        float angle = Mathf.Pi * .5f - 1.442f * Math.Max(0, time - .47f);
        float radius = 60 * Mathf.Clamp((time - .17f) / .30f, 0, 1);
        return (Vector2.FromAngle(angle) * radius).Lerp(Vector2.Zero, Mathf.Clamp((time - 14) / .4f, 0, 1));
    }

    internal static Key[] Steer(float time, Vector2 position, bool delayed)
    {
        if (delayed && time < .92f) return [];
        // Leave room for a full 30 Hz movement step and a frame of input latency.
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
