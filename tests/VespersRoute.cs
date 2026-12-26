using Godot;

internal static class VespersRoute
{
    // One playable route. Each command is an ordinary eight-way input at 30 Hz.
    private static readonly (int Frame, int Hold, int X, int Y)[] Route = [
        (18, 5, 1, 1), (34, 6, -1, -1), (40, 5, 0, -1), (53, 2, -1, 1),
        (55, 8, 0, 1), (72, 8, -1, -1), (80, 4, 0, -1), (91, 9, 1, 0),
        (117, 9, 1, 1), (126, 3, 0, 1), (144, 7, -1, 1), (151, 3, -1, 0),
        (168, 4, -1, -1), (172, 3, -1, 0), (188, 2, -1, -1), (190, 8, 0, -1),
        (206, 6, 1, -1), (212, 5, 1, 0), (223, 8, 1, 1), (231, 2, 0, 1)
    ];

    internal static Vector2 Position(float time)
    {
        Vector2 p = default;
        foreach (var (frame, length, x, y) in Route)
            p += new Vector2(x, y).Normalized() * Mathf.Clamp(time * 30 - frame, 0, length) * 10;
        return p;
    }

    // Integration probes steer only through ordinary keys. After a delayed
    // entry, catch up to the same route rather than moving the SOUL directly.
    internal static Key[] Steer(float time, Vector2 position, bool delayed)
    {
        if (delayed && time < 1.16f) return [];
        var delta = Position(time + .029f) - position;
        var x = Mathf.Abs(delta.X);
        var y = Mathf.Abs(delta.Y);
        var horizontal = delta.X > 0 ? Key.Right : Key.Left;
        var vertical = delta.Y > 0 ? Key.Down : Key.Up;
        if (Mathf.Max(x, y) < 4.25f) return [];
        if (x > y * 2.4f) return [horizontal];
        if (y > x * 2.4f) return [vertical];
        return [horizontal, vertical];
    }
}
