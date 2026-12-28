using Godot;

// Test input for the upright frame. One tick is 1/30 s and one step is
// ten pixels. Report actual coordinates so a missed input can be corrected.
internal static class WildfireRoute
{
    private static readonly (int Frame, int X, int Y)[] Turns =
    [
        (55,0,0), (59,0,-40), (153,0,-40), (156,-30,-40), (167,-30,-40),
        (172,20,-40), (186,20,-180), (204,20,-180), (212,-60,-180),
        (236,-60,-180), (242,0,-180), (249,0,-110), (255,60,-110),
        (271,60,-110), (274,60,-140), (290,60,-140), (298,60,-220),
        (328,60,-220), (335,-10,-220), (344,-10,-130), (348,-10,-170),
        (350,-10,-170), (356,50,-170), (372,50,-170), (377,50,-220),
        (381,50,-220), (383,30,-220), (385,30,-220), (387,10,-220),
        (391,10,-220), (394,40,-220), (406,40,-100), (408,40,-120)
    ];

    internal static Vector2 Position(float time)
    {
        float frame = time * 30;
        if (frame < Turns[0].Frame) return Vector2.Zero;
        for (int i = 1; i < Turns.Length; i++)
        {
            var (end, x, y) = Turns[i];
            if (frame > end) continue;
            var (start, a, b) = Turns[i - 1];
            return new Vector2(a, b).Lerp(new Vector2(x, y), (frame - start) / (end - start));
        }
        return new Vector2(Turns[^1].X, Turns[^1].Y);
    }

    internal static Key[] Steer(float time, Vector2 position, float lead = .055f)
    {
        var d = Position(time + lead) - position;
        float x = Math.Abs(d.X), y = Math.Abs(d.Y);
        if (Math.Max(x, y) <= 5.01f) return [];
        var horizontal = d.X > 0 ? Key.Right : Key.Left;
        var vertical = d.Y > 0 ? Key.Down : Key.Up;
        if (x > y * 1.8f) return [horizontal];
        if (y > x * 1.8f) return [vertical];
        return [horizontal, vertical];
    }
}
