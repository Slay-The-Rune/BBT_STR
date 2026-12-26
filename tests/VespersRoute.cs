using Godot;

internal static class VespersRoute
{
    // Independent waypoints for the live keyboard probe. Wait for the
    // opening to pass, then walk to the next visible circle at normal speed.
    internal static readonly (float At, Vector2 Target)[] Moves = [
        (1.56f, new(-64, -52)), (2.92f, new(4, 38)), (4.28f, new(-60, -31)),
        (5.64f, new(8, 40)), (7.00f, new(82, -18)), (8.41f, new(0, 62)),
        (9.81f, new(-88, 0)), (10.93f, new(-50, -72)), (11.93f, new(36, -80)),
        (12.93f, new(80, 0))
    ];
    internal const float Clear = 13.92f;

    internal static Vector2 Position(float time)
    {
        var p = Vector2.Zero;
        foreach (var (at, target) in Moves)
        {
            if (time <= at) break;
            var delta = target - p;
            float diagonal = Math.Min(Math.Abs(delta.X), Math.Abs(delta.Y));
            float length = (time - at) * 300;
            var direction = new Vector2(Mathf.Sign(delta.X), Mathf.Sign(delta.Y));
            p += direction * Math.Min(diagonal, length / MathF.Sqrt(2));
            if (length <= diagonal * MathF.Sqrt(2)) break;
            p = p.MoveToward(target, length - diagonal * MathF.Sqrt(2));
        }
        return p;
    }

    internal static Key[] Steer(float time, Vector2 position, bool delayed)
    {
        if (delayed && time < 2.03f) return [];
        var delta = Position(time + .046f) - position;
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
