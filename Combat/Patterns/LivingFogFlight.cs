using Godot;

namespace BBT_STR.Combat.Patterns;

/// <summary>Positions are in the interior, speeds in pixels/second. One cast has one vent.</summary>
internal static class LivingFogPlan
{
    internal const int Breath = 95, Bloat = 96, Blast = 97, Ram = 98;
    internal const int SmallCount = 4;
    internal const float LightRadius = 27f;
    internal const float Wall = 19f;
    internal const float RamRadius = 45f;
    internal const float BlastRadius = 37f;
    internal static DanmakuArenaOpenConfig Opening() =>
        DanmakuArenaOpenConfig.Custom(Vector2.One * (DanmakuArena.ArenaSize * .66f))
            with { SoulColor = DanmakuSoulColor.Red };

    internal readonly record struct Vent(Vector2 Point, Vector2 Inward)
    {
        internal Vector2 Across => new(-Inward.Y, Inward.X);

        internal Vector2 Mouth(int lane, bool heavy) => Point + Inward * 32f
            + Across * (heavy ? 0f : (lane - 1.5f) * 12f);

        internal LivingFogFlight Launch(int lane, bool heavy, Vector2 target)
        {
            var origin = Mouth(lane, heavy);
            var heading = target - origin;
            // Keep a minimum forward component when the player hugs the firing wall.
            var forward = Mathf.Max(40f, heading.Dot(Inward));
            var lateral = Mathf.Clamp(heading.Dot(Across), -forward, forward);
            if (!heavy)
                lateral += (lane - 1.5f) * 12f;
            var direction = (Inward * forward + Across * lateral).Normalized();
            return new(origin, direction * (heavy ? 60f : 110f), heavy, lane % 2 == 0 ? 1f : -1f);
        }
    }

    internal static Vent ChooseVent(Random rng, Vector2 size)
    {
        var offset = .30f + rng.NextSingle() * .40f;
        return rng.Next(4) switch
        {
            0 => new(new(size.X * offset, 0), Vector2.Down),
            1 => new(new(size.X, size.Y * offset), Vector2.Left),
            2 => new(new(size.X * offset, size.Y), Vector2.Up),
            _ => new(new(0, size.Y * offset), Vector2.Right)
        };
    }
}

internal sealed class LivingFogFlight(Vector2 position, Vector2 velocity, bool heavy, float spin)
{
    internal const float StepSeconds = 1f / 120f;
    internal Vector2 Center { get; private set; } = position;
    internal Vector2 Velocity { get; private set; } = velocity;
    internal float Radius => heavy ? 11f : 5.5f;
    internal float Age { get; private set; }
    internal float Pressure => Mathf.Clamp(_closeTime / .092f, 0, 1);
    internal float Bend { get; private set; }
    private float _closeTime;
    private float _hand;
    private readonly Vector2 _jet = velocity.Normalized();

    // Four substeps per logic frame. Never snap to the halo: moving the heart into a
    // sliding bomb must still let it cross the field and hit the heart.
    internal FlightEnd Step(Vector2 size, Rect2? heart)
    {
        const float dt = StepSeconds;
        Age += dt;
        if (heavy && Age < .49f)
            Velocity += _jet * (296f * dt);

        Bend = 0;
        if (heart is { } box)
        {
            if (heavy && Touching(box)) return FlightEnd.Contact;
            var offset = Center - box.GetCenter();
            var distance = offset.Length();
            var normal = offset / Mathf.Max(distance, .001f);
            var inwardSpeed = -Velocity.Dot(normal);
            // The light touches the bomb's facing surface. Its outer radius is exactly
            // 27 px for both sizes. The inner 13 px leave no room to turn.
            var gap = distance - Radius;
            if (gap is > 13f and < LivingFogPlan.LightRadius && inwardSpeed > 0)
            {
                var across = new Vector2(-normal.Y, normal.X);
                var slip = Velocity.Dot(across);
                if (_hand == 0)
                    _hand = Mathf.Abs(slip) < 1f ? spin : Mathf.Sign(slip);
                var strength = Mathf.SmoothStep(0f, .21f, 1f - gap / LivingFogPlan.LightRadius);
                // A head-on heavy charge carries through. A glancing impact has leverage.
                var leverage = heavy ? Mathf.Clamp(Mathf.Abs(slip) / 100f, 0, 1) : 1f;
                Bend = strength * leverage;
                var speed = Velocity.Length();
                var tangent = across * _hand;
                var target = (tangent + normal * .16f).Normalized() * speed;
                Velocity = Velocity.MoveToward(target, (heavy ? 2210f : 2140f) * Bend * dt);
                Velocity = Velocity.Normalized() * speed;
            }
        }

        Center += Velocity * dt;
        if (heavy && heart is { } hit)
        {
            if (Touching(hit)) return FlightEnd.Contact;
            var close = Center.DistanceSquaredTo(hit.GetCenter()) < 27f * 27f;
            _closeTime = close ? _closeTime + dt : 0f;
            if (Pressure >= 1f)
                return FlightEnd.Proximity;
        }

        var inset = heavy ? LivingFogPlan.Wall * .61f : -Radius;
        var edge = Center.Clamp(Vector2.One * inset, size - Vector2.One * inset);
        if (edge != Center)
        {
            if (heavy) Center = edge;
            return FlightEnd.Wall;
        }
        return FlightEnd.Flying;
    }

    private bool Touching(Rect2 box) => Center.DistanceSquaredTo(Center.Clamp(box.Position, box.End)) <= Radius * Radius;
}

internal enum FlightEnd { Flying, Contact, Proximity, Wall }

/// <summary>Analytic linear drag with terminal rise and a side wind that grows as the impulse decays.</summary>
internal readonly record struct FogCinder(Vector2 Origin, Vector2 Impulse, float Phase, float Radius, float Life)
{
    internal Vector2 At(float age)
    {
        var drag = 3.8f + Radius * .17f;
        var travel = (1f - Mathf.Exp(-drag * age)) / drag;
        var drift = Mathf.Sin(Phase + age * 5.2f) - Mathf.Sin(Phase);
        return Origin + Impulse * travel + new Vector2(drift * (1f - Mathf.Exp(-age * 5f)) * 6.5f,
            -(age - travel) * (67f - Radius * 3f));
    }
}
