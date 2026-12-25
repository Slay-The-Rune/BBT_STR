using Godot;

namespace BBT_STR.Combat.Patterns;

internal static class KnowledgeRules
{
    internal static readonly Vector2 GiftFrame = new(712, 454);
    internal const float PageOffset = 180;

    internal static int? Touch(Rect2 soul, Rect2 first, Rect2 second) =>
        soul.Intersects(first, true) ? 0 : soul.Intersects(second, true) ? 1 : null;

    internal const int Bursts = 3, Rows = 5, Rays = 6;
    internal const float Cycle = 2.26f, Wind = .91f, Contact = .368f;
    internal const float Pitch = 76, WordWidth = 56;
    internal const float HalfBeat = 30f / 132f;
    internal const float WrapAngle = 42f * Mathf.Pi / 180;
    internal static int Damage(int total, int burst) => (total + 2 - burst) / 3;
    internal static int Gap(int burst) => burst switch { 0 => 0, 1 => -1, _ => 1 };

    internal static float Lift(float t, float height)
    {
        if (t < 0 || t >= 2.11f) return 0;
        if (t < .2f) return -34 * Mathf.SmoothStep(0, .2f, t);
        if (t < Contact) return Mathf.Lerp(-34, height, Mathf.Pow((t - .2f) / (Contact - .2f), 2.1f));
        if (t < Contact + .053f) return height;
        var ledge = height * .42f;
        if (t < .7f) return Mathf.Lerp(height, ledge, Mathf.SmoothStep(Contact + .053f, .7f, t));
        if (t < 1.64f) return ledge - 11 * Mathf.Sin(Mathf.Pi * (t - .7f) / .94f);
        return ledge * (1 - Mathf.SmoothStep(1.64f, 2.11f, t));
    }

    // The slot and the angle are chosen once per wave. Every ray crosses the
    // aiming plane from the same origin. Even near the centre it has an X component.
    internal static Vector2 Ray(Vector2 delta, int wave, int row, int ray)
    {
        var bin = ray - 3;
        if (bin >= Gap(wave)) bin++;
        var dx = delta.X + bin * Pitch + (row - 2) * 1.6f;
        if (Math.Abs(dx) < 14) dx = dx < 0 ? -14 : 14;
        var speed = 483 + wave * 38 + row * 7 + Math.Abs(bin) * 4;
        return new Vector2(dx / Mathf.Max(190, delta.Y), -1) * speed;
    }

    internal static Vector2 Palm(Vector2 p, Vector2 size) =>
        p + new Vector2(14 - 28 * p.X / size.X, 36);

    internal static float Edge(float height, int hit) => height * (hit == 0 ? .40f : .60f);
    internal static bool Crushed(Rect2 soul, float height, int hit) => hit == 0 ?
        soul.Position.Y < Edge(height, hit) : soul.End.Y > Edge(height, hit);
    internal static Vector2 Eject(Vector2 p, Vector2 size, int hit)
    {
        var x = Mathf.Clamp(size.X * .5f + (size.X * .5f - p.X) * .36f, 20, size.X - 20);
        return new Vector2(x, size.Y * .5f + (hit == 0 ? 7 : -7));
    }
}
