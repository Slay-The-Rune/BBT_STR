using Godot;

namespace BBT_STR.Combat.Patterns;

/// <summary>Positions in the 336 px interior, in 30 Hz frames. Passing time is the
/// only input. A pause never changes the phase of a surviving pearl.</summary>
internal static class SeapunkScore
{
    internal const int Kick = 93, Spin = 94;
    internal static readonly Vector2 Arrival = new(150, 240);
    private static readonly Vector2 Center = new(168, 168);
    private static readonly Vector2[] Fork =
    [
        new(150,196), new(150,124), new(91,96), new(211,94),
        new(31,128), new(64,35), new(236,33), new(287,107),
        new(234,196), new(267,257), new(194,291), new(46,232), new(50,303)
    ];

    internal static int Count(bool spin, bool reinforced) =>
        reinforced ? (spin ? 24 : 21) : spin ? Fork.Length : 4;

    internal static Vector2 Position(bool spin, bool reinforced, int i, float frame)
    {
        if (reinforced) return spin ? Spiral(i, frame) : Rings(i, frame);
        var home = Fork[i];
        var settle = Mathf.SmoothStep(0, spin ? 34 : 46, frame);
        var launch = Mathf.Max(0, frame - (spin ? 73 : 94));
        var bob = Mathf.Sin((frame - 46) * Mathf.Pi / 30) * 2.5f;
        if (!spin)
        {
            var away = i switch
            {
                0 => new Vector2(0, -10),
                1 => new Vector2(0, -32),
                2 => new Vector2(-64, -40),
                _ => new Vector2(71, -36),
            };
            var down = Mathf.Min(launch, 17);
            var fall = 0.18f * down * down + 6.12f * (launch - down);
            return home + away * (1 - settle) + Vector2.Down * (bob + fall);
        }

        // First compress the two groups, then sweep across the field. The initial
        // choice has a generous stable window. The second knife can clear a flank.
        var r = home - Center;
        var travel = launch * Mathf.SmoothStep(0, 26, launch);
        var turn = travel * 0.038f;
        var squeeze = 1 - 0.50f * Mathf.Sin(Mathf.Min(1, travel / 102) * Mathf.Pi);
        var exit = Mathf.Max(0, travel - 93);
        return Center + r.Rotated(turn - (1 - settle) * 0.10f) * (squeeze + 0.095f * (1 - settle))
            + Vector2.Down * (bob + exit * 5.1f);
    }

    private static Vector2 Rings(int i, float f)
    {
        var inner = i < 9;
        var slot = inner ? i : i - 9;
        var angle = (slot + 0.5f) * Mathf.Tau / (inner ? 10 : 13)
            + (inner ? 0.70f - f * 0.018f : 2.3f + f * 0.012f);
        var radius = inner ? 84 + 18 * Mathf.Cos(f * 0.055f) : 190 - 61 * Mathf.SmoothStep(0, 56, f);
        radius -= 45 * Mathf.SmoothStep(86, 132, f);
        radius += 193 * Mathf.SmoothStep(138, 187, f);
        return Center + Vector2.FromAngle(angle) * radius;
    }

    private static Vector2 Spiral(int i, float f)
    {
        var arm = i / 8;
        var slot = i % 8;
        var radius = 51 + 17 * slot + 31 * Mathf.Cos(f * 0.068f - slot * 0.42f);
        radius += 209 * Mathf.SmoothStep(153, 210, f);
        var phase = arm * Mathf.Tau / 3 + slot * 0.34f + f * 0.034f;
        return Center + Vector2.FromAngle(phase) * radius;
    }

    internal static bool CanTeach(float frame)
    {
        var second = Position(false, false, 1, frame);
        return frame < 95 && Position(false, false, 2, frame).DistanceTo(second) <= CyanChain.Jump
            && Position(false, false, 3, frame).DistanceTo(second) <= CyanChain.Jump;
    }
}
