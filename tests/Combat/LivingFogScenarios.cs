using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using Godot;
using static BBT_STR.Combat.Patterns.LivingFogPlan;

internal static class LivingFogScenarios
{
    internal static void Run(Action<bool, string> check)
    {
        var config = Opening();
        check(config.Layout == DanmakuArenaLayout.Custom &&
            config.OuterSize.IsEqualApprox(Vector2.One * DanmakuArena.ArenaSize * .66f),
            "Living Fog opens at 66% on both axes");
        var size = Vector2.One * 213.6f;
        var center = size * .5f;
        var box = new Rect2(center - Vector2.One * 8, Vector2.One * 16);
        var rng = new Random(9631);
        var again = new Random(9631);
        var vents = Enumerable.Range(0, 100).Select(_ => ChooseVent(rng, size)).ToArray();
        check(vents.Select(v => v.Inward).Distinct().Count() == 4 &&
              vents.SequenceEqual(vents.Select(_ => ChooseVent(again, size))),
            "Living Fog repeats all four firing edges from the same random stream");

        static FlightEnd Fly(LivingFogFlight f, Vector2 extent, Rect2 hitbox)
        {
            for (var i = 0; i < 420; ++i)
            {
                var end = f.Step(extent, hitbox);
                if (end != FlightEnd.Flying) return end;
            }
            return FlightEnd.Flying;
        }

        var close = new LivingFogFlight(center + Vector2.Left * 17, Vector2.Right * 100f, false, 1f);
        close.Step(size, box);
        check(close.Bend == 0 && close.Velocity.Y == 0, "inner dead zone cannot rescue a late dodge");
        var slides = 0;
        var clear = 0;
        var headOn = 0;
        var deflected = 0;
        foreach (var vent in vents)
        {
            for (var lane = 0; lane < SmallCount; lane++)
            {
                var f = vent.Launch(lane, false, center);
                var bend = false;
                var closest = float.MaxValue;
                for (var tick = 0; tick < 420; tick++)
                {
                    if (f.Step(size, box) == FlightEnd.Wall) break;
                    bend |= f.Bend > .01f;
                    closest = Math.Min(closest, f.Center.DistanceTo(center));
                }
                if (bend) slides++;
                if (closest > 17 && !new Rect2(Vector2.Zero, size).HasPoint(f.Center)) clear++;
            }

            var direct = vent.Launch(0, true, center);
            if (Fly(direct, size, box) == FlightEnd.Contact && direct.Velocity.Length() > 178f) headOn++;
            var glance = vent.Launch(0, true, center);
            var side = glance.Velocity.Normalized().Orthogonal();
            var shifted = new Rect2(box.Position + side * 21f, box.Size);
            if (Fly(glance, size, shifted) == FlightEnd.Wall &&
                Mathf.Abs(glance.Velocity.Normalized().Dot(side)) > .2f) deflected++;
        }
        check(slides == 400 && clear == 400, $"all 400 small bombs slide past the halo and leave ({slides}, {clear})");
        check(headOn == vents.Length && deflected == vents.Length,
            $"heavy bomb accelerates through a direct line ({headOn}) and bends on a glancing pass ({deflected})");
        var trapped = new LivingFogFlight(center + Vector2.Right * 23, Vector2.Zero, true, 1);
        check(Fly(trapped, size, box) == FlightEnd.Proximity, "a stalled heavy bomb detonates without touching");
        var touched = new LivingFogFlight(center + Vector2.Right * 19, Vector2.Right * 195, true, 1);
        check(touched.Step(size, box) == FlightEnd.Contact, "a moving heart triggers the bomb even on its way out");
        var cinder = new FogCinder(Vector2.Zero, new Vector2(-300, 240), 0, 4, 2);
        check(cinder.At(.01f).X < -2 && cinder.At(.01f).Y > 2 && cinder.At(1.25f).Y < 0 &&
            cinder.At(.9f).X < cinder.At(1.3f).X, "mist debris inherits impact velocity, slows, rises and drifts");
    }
}
