namespace BBT_STR.Combat;

/// <summary>Hold units used by the Yellow SOUL and the Cyan draw cut.</summary>
internal static class SoulCharge
{
    internal const float Start = 50f;
    internal const float Full = 120f;
    internal const float PerSecond = 120f;
    internal static float Pitch(float held) => Math.Clamp(.1f + .9f * (held - Start) / (Full - Start), .1f, 1f);
}
