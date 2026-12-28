using BBT_STR.Combat.Patterns;
using Godot;
using Fire = BBT_STR.Combat.Patterns.KnowledgeWildfire;

internal static class WildfireScenarios
{
    private static readonly Vector2 Half = new(8, 8);

    internal static void Run(Action<bool, string> check)
    {
        check(Fire.Width * 3 <= Fire.Height && Fire.Angle(0) < -.20f && Fire.Angle(Fire.End) == 0,
            "the tall frame starts tilted and comes to rest upright");
        var fire = new Fire();
        bool hit = false;
        int airborne = 0, heavy = 0;
        float turn = 0;
        for (int tick = 1; tick <= Fire.End * Fire.Rate; tick++)
        {
            float t = tick / (float)Fire.Rate;
            hit |= fire.Advance(t, Vector2.Zero, Half);
            float y = Fire.Offset(t).Y;
            float acceleration = (Fire.Offset((tick + 1f) / Fire.Rate).Y + Fire.Offset((tick - 1f) / Fire.Rate).Y - 2 * y)
                * Fire.Rate * Fire.Rate;
            if (acceleration > 796 && acceleration < 814) airborne++;
            if (acceleration < -1600) heavy++;
            turn = Math.Max(turn, Fire.Angle(t));
            for (int i = 0; i < fire.Born; i++)
            {
                var l = fire.Letters[i];
                var extent = l.Position.Abs() + Vector2.One * (float)l.Radius;
                if (!extent.IsFinite() || extent.X > Fire.Width * .5f + .001f || extent.Y > Fire.Height * .5f + .001f)
                    throw new Exception($"escaped wildfire letter {i} at {tick}");
                if (l.Dangerous && (tick - l.Lit < Fire.Warm || t >= Fire.Stop))
                    throw new Exception($"wildfire contact outside the hot phase at {tick}");
                if (l.Start == tick && (t < Fire.Beat(l.Wave) || l.Position.DistanceTo(Fire.Socket(l.Wave)) > 56))
                    throw new Exception($"wildfire letter {i} detached from wrist {l.Wave}");
            }
        }
        check(airborne > 180 && heavy > 60 && turn > .34f,
            "six falls and hard catches move the walls independently of the SOUL");
        check(fire.Letters.Select(l => l.Emission).Distinct().Count() == Fire.Count &&
            fire.Letters.Select(l => l.Id).SequenceEqual(Enumerable.Range(0, Fire.Count)),
            "each wrist has independent emission slots and contiguous glyph indices");
        check(Fire.Count == 58 && fire.Born == Fire.Count && fire.Ignited == Fire.Count && fire.Active == 0 && hit,
            "the wildfire reaches the centre and stops before the hands fold");
        foreach (var group in fire.Letters.GroupBy(l => l.Wave))
        {
            var seed = group.Single(l => l.Wick);
            check(group.Count() == (group.Key < 4 ? 10 : 9) && group.Last() == seed && seed.Source < 0 &&
                  seed.Start == (int)Math.Ceiling((Fire.Beat(group.Key) + .368) * Fire.Rate) &&
                  group.All(l => l.Start < seed.Lit) &&
                  group.Where(l => !l.Wick).All(l => l.Source >= 0 && l.Lit > seed.Lit &&
                      l.Lit > fire.Letters[l.Source].Lit && l.Lit < Fire.Stop * Fire.Rate),
                $"last letter lights first, {group.Count() - 1} more catch from neighbours on hand {group.Key + 1}");
        }
        foreach (int fps in new[] { 30, 60, 90, 120 })
        foreach (float delay in new[] { -.05f, 0, .05f })
        {
            var current = new Fire();
            for (int i = 1; i < Fire.End * fps; i++)
            {
                float t = i / (float)fps;
                if (current.Advance(t, WildfireRoute.Position(t - delay), Half))
                    throw new Exception($"wildfire hit at {t:F3}, {fps} Hz, offset {delay}");
                if (i == 9 * fps && (current.Advance(t, Vector2.Zero, Half) || current.Tick != 9 * Fire.Rate))
                    throw new Exception("paused wildfire advanced");
            }
            current.Advance(Fire.End, WildfireRoute.Position(Fire.End), Half);
            check(current.Letters.All(l => l.Lit == fire.Letters[l.Id].Lit &&
                l.Position == fire.Letters[l.Id].Position && l.Source == fire.Letters[l.Id].Source),
                $"upright wildfire stays in sync and avoidable at {fps} Hz, offset {delay}");
        }
    }
}
