using Godot;

namespace BBT_STR.Combat.Patterns;

internal static class KinMotion
{
    internal static float OpenSize => 64f + 2 * DanmakuArena.FrameBorderWidth;
    internal static Vector2 RedSize => new(384 + DanmakuArena.FrameBorderWidth * 2,
        288 + DanmakuArena.FrameBorderWidth * 2);

    internal static Vector2 Dir(KinSide side) => side switch
    {
        KinSide.Left => Vector2.Left, KinSide.Right => Vector2.Right,
        KinSide.Up => Vector2.Up, _ => Vector2.Down,
    };

    internal static KinSide Nearest(Vector2 direction) => Math.Abs(direction.X) > Math.Abs(direction.Y)
        ? direction.X < 0 ? KinSide.Left : KinSide.Right
        : direction.Y < 0 ? KinSide.Up : KinSide.Down;

    internal static float Ramp(float f, float from, float to) => Mathf.Clamp((f - from) / (to - from), 0f, 1f);
    internal static float Ease(float f, float from, float to) => Mathf.SmoothStep(0, 1, Ramp(f, from, to));
    internal static float Pulse(float f, float at, float span) => 1f - Ease(Mathf.Abs(f - at), 0f, span);
    internal static Vector2 Arc(Vector2 a, Vector2 b, float t, float lift) =>
        a.Lerp(b, t) + Vector2.Up * (4 * lift * t * (1 - t));

    // Integral of a trapezoidal speed profile. Hold until A has both feet
    // under the rail, cruise at constant speed, then coast into the skid.
    internal static float ForestLap(float f, int end)
    {
        const int start = 36;
        var span = end - 21 - start;
        if (span <= 0) return 0;
        var ramp = Math.Min(19, span / 3f);
        var t = Mathf.Clamp(f - start, 0, span);
        if (t < ramp) return t * t / (2 * ramp * (span - ramp));
        if (t > span - ramp) return 1 - (span - t) * (span - t) / (2 * ramp * (span - ramp));
        return (t - ramp / 2) / (span - ramp);
    }

    internal static Vector2 RunOffset(float f, int end, bool following)
    {
        var up = Ease(f, 3, 20);
        var brake = Ease(f, end - 40, end - 19);
        var settle = Ease(f, end - 20, end);
        var pan = following ? -34 * Pulse(f, 31, 7) + 255 * Ease(f, 33, 54)
            - 206 * Ease(f, 54, 78) - 153 * Ease(f, end - 52, end - 28) + 104 * Ease(f, end - 28, end - 10) : 0;
        return new Vector2(32 * up - 39 * brake + 7 * settle + pan,
            (1 - brake) * up * 6 * Mathf.Sin(f * 0.67f) - 9 * Pulse(f, end - 15, 9)
            - 24 * up * (1 - settle));
    }

    // The folded leaf makes a single outside turn. Once it has entered the
    // square, all attacks have identical end speed and reach the same shield rim.
    internal static Vector2 Projectile(KinBeat beat, float f)
    {
        var axis = Dir(beat.Side);
        var left = beat.At - f;
        if (!beat.Fold || left <= 14)
            return axis * (61 + left * 7.1f + 0.048f * left * left);
        var t = Ramp(left, 14, 26);
        var radius = 170 + 72 * Mathf.Sin(t * Mathf.Pi) + 17 * t;
        return axis.Rotated(Mathf.Pi * t * ((beat.At & 1) == 0 ? 1 : -1)) * radius;
    }
}
