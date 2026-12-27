using Godot;

namespace BBT_STR.Combat.Patterns;

/// <summary>One ballistic throw. The catch point is fixed when the card leaves the SOUL.</summary>
internal readonly record struct HopperCardFlight(Vector2 Origin, Vector2 CatchPoint)
{
    internal const float ReachAt = .31f;
    internal const float CatchAt = .44f;
    internal const float HoldAt = .76f;
    internal const float End = .90f;

    internal readonly record struct Pose(Vector2 Center, Vector2 Scale, float Angle, Vector2 Grip, float Reach);

    internal Pose Sample(float age, Vector2 marker, Vector2 markerScale, float markerAngle)
    {
        var fly = Mathf.Clamp(age / CatchAt, 0, 1);
        var pull = Mathf.Clamp((age - CatchAt) / (HoldAt - CatchAt), 0, 1);
        var open = HopperCoils.Ease(age / .087f);
        var carry = HopperCoils.Ease(pull);
        // Keep the launch flat for the first few frames, then let the card spring open and tumble.
        var scale = new Vector2(.16f + .04f * open, .018f + .182f * open).Lerp(markerScale, carry);
        var angle = -Mathf.Tau * (1 - fly) + markerAngle * carry;
        var center = Origin.Lerp(CatchPoint, fly) + Vector2.Up * (4 * 120 * fly * (1 - fly));
        if (age >= CatchAt)
        {
            // The pincer gives under the impact before swinging the card into the hand.
            center = CatchPoint.BezierInterpolate(CatchPoint + new Vector2(76, 52),
                marker + new Vector2(112, 6), marker, pull);
            angle += .33f * Mathf.Sin(Mathf.Pi * pull);
        }

        var reach = HopperCoils.Ease((age - ReachAt) / (CatchAt - ReachAt))
            * (1 - HopperCoils.Ease((age - HoldAt) / (End - HoldAt)));
        var grip = age < CatchAt ? CatchPoint + Vector2.Up * 39
            : center + (Vector2.Up * (195 * scale.Y)).Rotated(angle);
        return new(center, scale, angle, grip, reach);
    }
}
