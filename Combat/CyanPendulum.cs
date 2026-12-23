using Godot;

namespace BBT_STR.Combat;

/// <summary>Size the pendulum from the available screen, keeping the chain taut.
/// The centre passes through the bottom twice per second, completing one full swing.</summary>
internal readonly record struct CyanPendulum(Vector2 Pivot, float Radius, float Length, float Arc)
{
    internal static CyanPendulum Fit(Vector2 size)
    {
        var r = Mathf.Min(size.Y * 0.275f, size.X * 0.30f);
        var reach = size.X * 0.5f - r * 0.96f;
        var rise = Mathf.Min(0.224f * size.Y, reach * 0.41f);
        var length = (reach * reach + rise * rise) / (2 * rise);
        return new(new(size.X * 0.5f, size.Y * 0.655f - length), r, length,
            2 * Mathf.Atan(rise / reach));
    }

    internal float Angle(float seconds) => Arc * Mathf.Cos(Mathf.Tau * seconds);
    internal Vector2 Center(float seconds) => Pivot + Vector2.Down.Rotated(Angle(seconds)) * Length;
}
