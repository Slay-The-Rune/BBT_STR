using Godot;
using BBT_STR.Combat.Patterns;

internal static class VespersScenarios
{
    private static readonly Vector2 Half = new(8, 8);

    internal static void Run(Action<bool, string> check)
    {
        foreach (int fps in new[] { 30, 60, 90, 120 })
        {
            foreach (int shift in new[] { -2, 0, 2 })
            {
                var stage = new KnowledgeVespers();
                int groups = 0;
                for (int i = 0; i <= 9 * fps; i++)
                {
                    float t = i / (float)fps;
                    var point = VespersRoute.Position(t - shift / 30f);
                    int contact = stage.Advance(t, point, Half);
                    if (contact != 0) throw new Exception($"vespers {fps} Hz {shift}f at {t:F3}, {point}, hit {contact:X}");
                    foreach (var bead in stage.Beads)
                        if (bead.Active) groups |= 1 << bead.Group;
                }
                check(groups == (1 << KnowledgeVespers.RecallBase) - 1 &&
                    stage.Imprints == 4 && stage.Beads.IsEmpty && stage.Tails.IsEmpty,
                    $"vespers {fps} Hz, offset {shift}, 17 attacks dodged, clears before grip");
            }
        }

        check(KnowledgeRules.Overload == 22 && KnowledgeRules.DeadlyOverload == 24,
            "overload has one displayed per-hit value at each difficulty");
        var repeated = new KnowledgeVespers();
        var claimed = new HashSet<int>();
        var keys = new HashSet<int>();
        int beams = 0;
        for (int i = 0; i <= 8 * 120 + 12; i++)
        {
            float t = i / 120f;
            repeated.Advance(t, Vector2.Zero, Half);
            keys.Clear();
            foreach (var b in repeated.Beads)
                if (!keys.Add(b.Key)) throw new Exception($"duplicate pearl {b.Key} at {t:F3}");
            if (!repeated.ClaimContact()) continue;
            if (!claimed.Add(repeated.ContactKey) || repeated.ClaimContact())
                throw new Exception($"duplicate contact at {t:F3}");
            if (repeated.ContactKey >= KnowledgeVespers.RecallBase * KnowledgeVespers.SlotsPerGroup) beams++;
        }
        check(repeated.ResolvedCount > 4 && beams == 4,
            "individual contacts have stable identities, no section cap, and four distinct beams");
        var lockTest = new KnowledgeVespers();
        lockTest.Advance(.84f, new Vector2(18, 30), Half);
        lockTest.Advance(.88f, new Vector2(30, 30), Half);
        var first = lockTest.Stamp(0);
        lockTest.Advance(1.43f, new Vector2(125, 19), Half);
        check(first.DistanceTo(new Vector2(24, 30)) < .001f && lockTest.Stamp(0) == first,
            "a verse interpolates the lock instant, then leaves the old position behind");
        check(!KnowledgeVespers.Firing(.59f) && KnowledgeVespers.Firing(.60f) &&
            KnowledgeVespers.Firing(.739f) && !KnowledgeVespers.Firing(.741f),
            "only the bright part of a verse is dangerous");
        var idle = new KnowledgeVespers();
        int hits = 0;
        for (int i = 0; i <= 9 * 30; i++)
        {
            float t = i / 30f;
            int mask = idle.Advance(t, Vector2.Zero, Half);
            if ((t <= .4f || t > 8.08f) && mask != 0)
                throw new Exception($"vespers warning or return hurt the SOUL at {t:F2}");
            hits |= mask;
        }
        check((hits & (15 << KnowledgeVespers.RecallBase)) == 15 << KnowledgeVespers.RecallBase &&
            (hits & (7 << KnowledgeVespers.WheelBase)) == 7 << KnowledgeVespers.WheelBase,
            "all four beams and all three concentric rings reach a stationary heart");
        var grid = new KnowledgeVespers();
        var blocked = new bool[41, 41];
        int covered = 0;
        for (int i = 0; i <= 8 * 120 + 12; i++)
        {
            grid.Advance(i / 120f, Vector2.Zero, Half);
            foreach (var b in grid.Beads)
            {
                if (!b.Active) continue;
                int x = Mathf.RoundToInt(b.Center.X / 8);
                int y = Mathf.RoundToInt(b.Center.Y / 8);
                for (int j = Math.Max(-20, x - 2); j <= Math.Min(20, x + 2); j++)
                for (int k = Math.Max(-20, y - 2); k <= Math.Min(20, y + 2); k++)
                    if (!blocked[j + 20, k + 20] && KnowledgeVespers.Touches(new Vector2(8 * j, 8 * k) - b.Center, Half, b.Radius))
                    {
                        blocked[j + 20, k + 20] = true;
                        covered++;
                    }
            }
        }
        check(covered == blocked.Length, $"even without recall beams the curtains and wheels cover {covered}/{blocked.Length} stationary samples");

        check(KnowledgeVespers.Touches(new Vector2(15, 0), Half, 7) &&
            !KnowledgeVespers.Touches(new Vector2(14, 14), Half, 7),
            "pearls use a disc against the actual SOUL box, excluding the halo");
    }
}
