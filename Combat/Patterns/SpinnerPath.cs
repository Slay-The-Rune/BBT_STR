using Godot;

namespace BBT_STR.Combat.Patterns;

internal static class SpinnerPath
{
    internal const int Oil = 7, Slam = 8, Rage = 9;
    internal const float Radius = 36;
    internal static readonly Vector2 Frame = new(456, 360);
    internal const int DropCount = 22;
    internal const float SprayStart = 6.95f, SprayEnd = 22.4f;

    internal static float Smooth(float t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    internal readonly record struct Charge(Vector2 Start, Vector2 End, float Duration)
    {
        internal Vector2 Forward => (End - Start).Normalized();
        internal float ImpactSpeed => Start.DistanceTo(End) * .88f / Duration;
        internal Vector2 At(float t) => Start.Lerp(End, t * (1.12f - .12f * t));

        // Restitution at the wall, then dv/dt = -k v in water. Measure the
        // rebound from shell contact, never from the monster's world anchor.
        internal Vector2 Rebound(float seconds)
        {
            const float restitution = .52f, k = 5.1f;
            float distance = restitution * ImpactSpeed / k * (1 - MathF.Exp(-k * seconds));
            return End - Forward * distance;
        }
    }

    internal static Charge First(Vector2 box, float aimY, bool rage)
    {
        float y = Math.Clamp(aimY, Radius, box.Y - Radius);
        return new(new(box.X + 64, y), new(Radius, y), rage ? .44f : .5f);
    }

    internal static Charge Next(Vector2 box, Vector2 from, Vector2 target)
    {
        // Intersect the ray with the rectangle inset by the shell radius.
        // An aim on the same wall must still launch into the frame.
        var min = Vector2.One * Radius;
        var max = box - min;
        var aim = target.Clamp(min, max) - from;
        if (from.X <= min.X + .1f) aim.X = MathF.Max(aim.X, 30);
        if (from.X >= max.X - .1f) aim.X = MathF.Min(aim.X, -30);
        if (from.Y <= min.Y + .1f) aim.Y = MathF.Max(aim.Y, 30);
        if (from.Y >= max.Y - .1f) aim.Y = MathF.Min(aim.Y, -30);
        if (aim.LengthSquared() < 1) aim = box / 2 - from;
        static float Limit(float x, float dx, float lower, float upper) =>
            MathF.Abs(dx) < .0001f ? float.PositiveInfinity : ((dx > 0 ? upper : lower) - x) / dx;
        float t = MathF.Min(Limit(from.X, aim.X, min.X, max.X), Limit(from.Y, aim.Y, min.Y, max.Y));
        var to = (from + aim * t).Clamp(min, max);
        return new(from, to, Math.Clamp(to.DistanceTo(from) / 990f, .23f, .48f));
    }

    internal static Vector2 Wall(Vector2 box, Charge run)
    {
        var p = run.End;
        if (MathF.Min(p.X, box.X - p.X) <= MathF.Min(p.Y, box.Y - p.Y))
            return new(p.X < box.X / 2 ? 0 : box.X, p.Y);
        return new(p.X, p.Y < box.Y / 2 ? 0 : box.Y);
    }

    internal static float EmissionFrame(int i) => Mathf.Lerp(SprayStart, SprayEnd, (float)i / (DropCount - 1));

    internal readonly record struct WallHit(Vector2 Point, Vector2 Inward, float Fraction);

    // Sweep the centre against the four radius-inset sides. A corner crossed
    // within one display frame produces one splash on the first side reached.
    internal static WallHit? InkContact(Vector2 box, float radius, Vector2 from, Vector2 to)
    {
        var lo = Vector2.One * radius;
        var hi = box - lo;
        if (to.X > lo.X && to.X < hi.X && to.Y > lo.Y && to.Y < hi.Y) return null;

        static float Crossing(float start, float end, float min, float max)
        {
            if (end > min && end < max) return float.PositiveInfinity;
            if (start <= min || start >= max) return 0;
            return ((end <= min ? min : max) - start) / (end - start);
        }
        float tx = Crossing(from.X, to.X, lo.X, hi.X);
        float ty = Crossing(from.Y, to.Y, lo.Y, hi.Y);
        float t = MathF.Min(tx, ty);
        var normal = tx <= ty ? (to.X <= lo.X ? Vector2.Right : Vector2.Left)
                              : (to.Y <= lo.Y ? Vector2.Down : Vector2.Up);
        return new(from.Lerp(to, t).Clamp(lo, hi) - normal * radius, normal, t);
    }

    internal static Vector2 DropPosition(Vector2 start, Vector2 velocity, float age)
    {
        // Oil keeps its launch direction while the water slows it. At low
        // speeds buoyancy becomes conspicuous and pulls the tail upwards.
        const float k = .54f;
        return start + velocity * ((1 - MathF.Exp(-k * age)) / k) + Vector2.Up * (13 * age * age);
    }
}
