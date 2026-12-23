using Godot;

namespace BBT_STR.Combat;

/// <summary>Undamped pendulum, starting at rest at the left extremum. Calibrate
/// gravity for the actual swing angle so changing the aspect ratio keeps the period.</summary>
internal sealed class CyanPendulum
{
    internal const float Period = 2f;
    private const int Steps = 120;
    private readonly float[] _quarter = new float[Steps + 1];

    internal Vector2 Pivot { get; }
    internal float Radius { get; }
    internal float Length { get; }
    internal float Arc { get; }
    internal float Gravity { get; }

    internal static CyanPendulum Fit(Vector2 size) => new(size);

    private CyanPendulum(Vector2 size)
    {
        Radius = Mathf.Min(size.Y * 0.275f, size.X * 0.30f);
        var reach = size.X * 0.5f - Radius * 0.96f;
        var rise = Mathf.Min(0.224f * size.Y, reach * 0.41f);
        Length = (reach * reach + rise * rise) / (2 * rise);
        // Leave room for the curved chain below the top HUD at both extremes.
        Pivot = new(size.X * 0.5f, size.Y * 0.676f - Length);
        Arc = 2 * Mathf.Atan(rise / reach);

        // T = 4 sqrt(L/g) K(sin(thetaMax/2)). Compute K by the arithmetic-geometric mean.
        double a = 1, b = Math.Cos(Arc / 2);
        for (var i = 0; i < 6; i++) (a, b) = ((a + b) / 2, Math.Sqrt(a * b));
        double omega = 2 * Math.PI / (Period * a);
        Gravity = (float)(Length * omega * omega);

        // Integrate theta'' = -g/L sin(theta) by velocity Verlet once at 240 Hz.
        // Mirroring this quarter cycle prevents drift and makes playback independent of FPS.
        var dt = Period / (4.0 * Steps);
        double angle = Arc, velocity = 0;
        _quarter[0] = Arc;
        for (var i = 1; i < Steps; i++)
        {
            velocity -= 0.5 * dt * omega * omega * Math.Sin(angle);
            angle += velocity * dt;
            velocity -= 0.5 * dt * omega * omega * Math.Sin(angle);
            _quarter[i] = (float)angle;
        }
        _quarter[Steps] = 0;
    }

    internal float Angle(float seconds)
    {
        var phase = Mathf.PosMod(seconds, Period) * 4 / Period;
        if (phase > 2) phase = 4 - phase;
        var index = (phase <= 1 ? phase : 2 - phase) * Steps;
        var i = Mathf.Clamp(Mathf.FloorToInt(index), 0, Steps - 1);
        var angle = Mathf.Lerp(_quarter[i], _quarter[i+1], index-i);
        return phase <= 1 ? angle : -angle;
    }

    internal Vector2 Center(float seconds) => Pivot + Vector2.Down.Rotated(Angle(seconds)) * Length;
}
