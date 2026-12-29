using Godot;

namespace BBT_STR.Combat;

internal static class UnderdocksFlow
{
    internal static float AirGap(float height) => Math.Min(height * .16f, Math.Clamp(height * .085f, 15f, 32f));

    // Keep this profile in step with the water shader. The rebound propagates
    // from the left edge at 410 px/s and decays behind the crest.
    internal static float Surface(float x, float height, float time, float sinceImpact)
    {
        float wave = 2.1f * MathF.Sin(.044f * x - 2.4f * time) + 1.3f * MathF.Sin(.083f * x + 3.1f * time);
        float t = sinceImpact - x / 410;
        if (t is >= 0 and < 2)
            wave -= 10 * MathF.Sin(15 * t) * MathF.Exp(-4 * t - .002f * x);
        float gap = AirGap(height);
        return Math.Clamp(gap + wave, gap * .4f, gap * 1.55f);
    }

    internal static float Drag(Vector2 heart, float height, float time, float sinceImpact)
    {
        float depth = heart.Y - Surface(heart.X, height, time, sinceImpact);
        float t = Math.Clamp(.5f + depth / 22, 0, 1);
        return 1 - .2f * t * t * (3 - 2 * t);
    }
}
