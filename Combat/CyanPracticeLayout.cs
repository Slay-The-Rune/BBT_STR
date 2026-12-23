using Godot;

namespace BBT_STR.Combat;

/// <summary>The layout editor's 13 targets. The initial fork gives eight hits
/// upwards and four to the right from the same starting point.</summary>
internal static class CyanPracticeLayout
{
    internal static readonly Vector2 Arrival = new(150, 240);
    private static readonly Vector2[] Fork =
    [
        new(150,196), new(150,124), new(91,96), new(211,94),
        new(31,128), new(64,35), new(236,33), new(287,107),
        new(234,196), new(267,257), new(194,291), new(46,232), new(50,303)
    ];

    internal static int Count => Fork.Length;
    internal static Vector2 Position(int index, float frame) =>
        Fork[index] + Vector2.Down * (Mathf.Sin(frame * Mathf.Pi / 30) * 2.5f);
}
