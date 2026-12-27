using Godot;

// Test input for the upright frame. One tick is 1/30 s and one step is
// ten pixels. Report actual coordinates so a missed input can be corrected.
internal static class WildfireRoute
{
    private static readonly (int Frame, int X, int Y)[] Turns =
    [
        (55,0,0), (58,0,-30), (156,0,-30), (163,-70,-30), (166,-70,-60),
        (171,-20,-60), (205,-20,-60), (215,-20,-160), (232,-20,-160),
        (239,-20,-230), (244,-70,-230), (256,-70,-230), (270,70,-230),
        (274,70,-230), (278,70,-190), (283,20,-190), (291,20,-190),
        (296,70,-190), (300,70,-230), (303,70,-230), (309,10,-230),
        (316,10,-160), (323,10,-230), (325,-10,-230), (331,-10,-230),
        (332,0,-230), (336,0,-230), (339,-30,-230), (347,-30,-150),
        (350,-60,-150), (361,-60,-150), (369,20,-150), (377,20,-230),
        (387,20,-230), (401,20,-90), (405,60,-90), (408,60,-120)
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
        if (Math.Max(x, y) < 5f) return [];
        var horizontal = d.X > 0 ? Key.Right : Key.Left;
        var vertical = d.Y > 0 ? Key.Down : Key.Up;
        if (x > y * 1.8f) return [horizontal];
        if (y > x * 1.8f) return [vertical];
        return [horizontal, vertical];
    }
}
