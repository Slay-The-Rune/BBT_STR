using Godot;

namespace BBT_STR.Combat.Patterns;

internal static class KnowledgeRules
{
    internal static Vector2[] LockTargets(Vector2 first, IEnumerable<Vector2> nearby) =>
        new[] { first }.Concat(nearby.Where(p => p.DistanceSquaredTo(first) <= 720 * 720)
            .OrderBy(p => p.DistanceSquaredTo(first))).ToArray();
    internal static int? Touch(Rect2 soul, Rect2 first, Rect2 second) =>
        soul.Intersects(first, true) ? 0 : soul.Intersects(second, true) ? 1 : null;

    // One hit per completed thrust. All words remain individual projectiles.
    internal static int Damage(int total, int burst) => (total + 2 - burst) / 3;
    internal const int Bursts = 3;
    internal const float Spacing = 65f;
    internal const float WordWidth = 60f;
    internal static int Gap(int burst) => burst switch { 0 => 0, 1 => -1, _ => 1 };
    internal const float Cycle = 1.93f;
    internal const float Wind = .89f;

    internal static float Lift(float t)
    {
        if (t < 0 || t >= .97f) return 0;
        if (t < .19f) return -25 * Mathf.SmoothStep(0, .19f, t);
        if (t < .32f) return Mathf.Lerp(-25, 111, Mathf.SmoothStep(.19f, .32f, t));
        if (t < .43f) return Mathf.Lerp(111, 92, Mathf.SmoothStep(.32f, .43f, t));
        return 92 * (1 - Mathf.SmoothStep(.43f, .97f, t));
    }
}

internal sealed class KnowledgeCharge
{
    private bool _down;
    internal float Held { get; private set; }
    internal bool Armed => Held >= SoulCharge.Full - .001f;
    internal bool Sound => Held >= SoulCharge.Start;
    internal float Amount => Mathf.Clamp(Held / SoulCharge.Full, 0, 1);
    internal bool Step(bool down, float dt)
    {
        var slash = _down && !down && Armed;
        _down = down;
        Held = down ? Mathf.Min(SoulCharge.Full, Held + SoulCharge.PerSecond * dt) : 0;
        return slash;
    }

    internal void Reset() { Held = 0; _down = false; }
}
