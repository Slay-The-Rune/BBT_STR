using Godot;

namespace BBT_STR.Combat;

/// <summary>The projected dial and the chain share a camera and an attachment point.
/// Times are relative to the start of free movement, never the OS clock.</summary>
internal readonly record struct CyanWatchPose(
    Vector2 Center, Vector2 Slope, float Radius, float Roll, float Velocity)
{
    internal const float Focal = 1450;
    internal const float ReturnSeconds = 0.20f;

    internal static CyanWatchPose At(CyanPendulum path, float time)
    {
        var t = Mathf.Max(0, time);
        var angle = path.Angle(t);
        var speed = 120 * (path.Angle(t + 1f/240) - path.Angle(t - 1f/240));
        var side = angle / path.Arc;
        var depth = 1 - side * side;
        var approach = Mathf.SmoothStep(-1.45f, 0, time);
        var radius = path.Radius * (1.016f + 0.046f * depth) * Mathf.Lerp(0.81f, 1, approach);
        var slope = new Vector2(-0.395f * side + 0.038f * speed, -0.098f + 0.14f * depth);
        return new(path.Center(t), slope, radius, angle - 0.022f * speed, speed);
    }

    internal Vector2 Project(Vector2 point)
    {
        var c = Mathf.Sqrt(1 - Slope.LengthSquared());
        var z = Slope.Dot(point);
        var plane = point - Slope * (z / (1 + c));
        return Center + plane.Rotated(Roll) * (Radius / 250 / (1 - z / Focal));
    }

    internal static float KnifeAngle(float time, float duration)
    {
        // Close the last few degrees early so the blade visibly locks at XII.
        var lockIn = Mathf.SmoothStep(duration - ReturnSeconds, duration - 0.12f, time);
        var sweep = Mathf.Clamp(time / duration, 0, 1);
        return -Mathf.Tau * Mathf.Lerp(sweep, 1, lockIn);
    }

    internal static Vector4 Quarters(float time, float duration)
    {
        float Light(int i)
        {
            var end = duration * i / 4;
            return 1 - Mathf.SmoothStep(end - (i == 4 ? ReturnSeconds : 0.115f), end, time);
        }
        return new(Light(1), Light(2), Light(3), Light(4));
    }
}
