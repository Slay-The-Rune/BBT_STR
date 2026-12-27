using BBT_STR.Combat.Patterns;
using Godot;

internal static class HopperProbe
{
    internal static void Run(Action<bool, string> check)
    {
        var orders = new HashSet<string>();
        var size = new Vector2(336, 336);
        for (var seed = 0; seed < 2000; ++seed)
        {
            var coils = new HopperCoils(size, new Random(seed));
            var order = string.Concat(Enumerable.Range(0, HopperCoils.Count).Select(i => coils[i].Left ? "L" : "R"));
            if (!orders.Add(order)) continue;
            var first = new HopperCoils.Pose(coils, HopperCoils.Turn * 1.4f);
            if (Math.Abs(first.Section(0).Top - first.Section(size.X).Top) < 80)
                throw new Exception($"First coil flattened the entire frame in {order}");
            foreach (var hz in new[] { 20, 30, 60, 120 })
            {
                var center = size * .5f;
                var idle = center;
                var caught = false;
                for (var frame = 0; frame <= Mathf.CeilToInt(HopperCoils.Duration * hz); frame++)
                {
                    var pose = new HopperCoils.Pose(coils, frame / (float)hz);
                    // Nine logic frames of reaction time, followed by slow horizontal movement.
                    if (pose.Fraction * HopperCoils.Turn >= .30f)
                        center.X = Mathf.MoveToward(center.X, pose.GapCenter.X, 150f / hz);
                    if (pose.Touches(new Rect2(center - Vector2.One * 8, Vector2.One * 16)))
                        throw new Exception($"Slow route blocked {order} {hz}Hz frame {frame}");
                    caught |= pose.Touches(new Rect2(idle - Vector2.One * 8, Vector2.One * 16));
                    idle = pose.Constrain(idle, Vector2.One * 20);
                    center = pose.Constrain(center, Vector2.One * 20);
                    foreach (var dx in new[] { -20, 20 })
                    {
                        var wall = pose.Section(center.X + dx);
                        if (center.Y - 19.99f < wall.Top || center.Y + 19.99f > wall.Bottom)
                            throw new Exception($"Heart clipped {order} {hz}Hz frame {frame}");
                    }
                }
                if (!caught) throw new Exception($"Idle soul never swept in {order} at {hz}Hz");
            }
            var end = new HopperCoils.Pose(coils, HopperCoils.Duration);
            var squeezed = end with { Pressure = 1 };
            var pocket = end.Section(end.GapCenter.X);
            var tight = squeezed.Section(end.GapCenter.X);
            if (pocket.Bottom - pocket.Top is < 40 or > 46 || tight.Bottom - tight.Top > 10
                || (squeezed with { Release = 1 }).Section(0) != new HopperCoils.Walls(0, 336))
                throw new Exception($"Last pocket {order} {pocket} squeezed {tight} release {(squeezed with { Release = 1 }).Section(0)}");
        }
        check(orders.Count > 1000, $"{orders.Count} Hopper orders have a slow route at 20/30/60/120 Hz and catch idle souls");
        var flight = new HopperCardFlight(new(160, 200), new(770, 98));
        HopperCardFlight.Pose At(float age) => flight.Sample(age, new(620, 280), new(.28f, .28f), .19f);
        var flat = At(0);
        var free = At(HopperCardFlight.ReachAt);
        var caughtCard = At(HopperCardFlight.CatchAt);
        var held = At(HopperCardFlight.HoldAt);
        check(flat.Center == flight.Origin && flat.Scale.Y < flat.Scale.X / 6 && flat.Reach == 0
            && free.Center.X > 580 && free.Center.Y < flight.CatchPoint.Y && free.Reach == 0
            && free.Scale.Y >= .19f, "the flattened card opens and flies freely before the second antenna moves");
        check(caughtCard.Center.IsEqualApprox(flight.CatchPoint) && caughtCard.Reach == 1
            && At(HopperCardFlight.CatchAt + .04f).Center.X > caughtCard.Center.X &&
            held.Center.IsEqualApprox(new(620, 280)) && held.Scale.IsEqualApprox(new(.28f, .28f))
            && At(HopperCardFlight.End).Reach < .001f, "the second antenna cushions the catch and returns to idle after handoff");
    }
}
