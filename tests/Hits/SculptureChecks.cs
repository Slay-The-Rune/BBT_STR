using BBT_STR.Combat.Patterns;

internal static class SculptureChecks
{
    internal static void Run()
    {
        static void Assert(bool valid)
        {
            if (!valid) throw new InvalidOperationException("Sculpture rule mismatch");
        }

        Assert(Enumerable.Range(0, 10).Select(SculptureRules.Tier).SequenceEqual([0, 0, 1, 1, 2, 2, 3, 3, 3, 3]));
        Assert(new[] { 0, 149, 150, 499, 500, 749, 750, 1000 }.Select(SculptureRules.Strikes)
            .SequenceEqual([3, 3, 2, 2, 1, 1, 0, 0]));
        Assert(StoneCuts.Cell(-1) == default && StoneCuts.Cell(289) == default);
        foreach (int hz in new[] { 30, 60, 120, 144 })
        {
            var hold = new SculptureSubmission();
            hold.Advance(true, .05f);
            for (int i = 0; i < hz / 2; i++) hold.Advance(true, 1f / hz);
            Assert(!hold.Complete && Math.Abs(hold.Progress - .5f) < .0001f);
            hold.Advance(false, 1f / hz);
            Assert(!hold.Inside && hold.Progress == 0);
            hold.Advance(true, 1f / hz);
            for (int i = 1; i < hz; i++) hold.Advance(true, 1f / hz);
            Assert(hold.Inside && !hold.Complete);
            hold.Advance(true, 1f / hz);
            Assert(hold.Complete && hold.Progress == 1);
            hold.Advance(false, .05f);
            Assert(hold.Complete);
        }
        var masks = new HashSet<StoneCuts>();
        for (int d = 0; d < 4; d++)
        {
            Assert(SculptureRules.Count(d) == new[] { 4, 3, 2, 2 }[d]);
            for (int v = 0; v < SculptureRules.Count(d); v++)
            {
                var rules = new SculptureRules(d, v);
                var random = new Random(111 + d);
                for (int i = 0; i < 50; i++)
                {
                    int next = SculptureRules.Pick(d, rules.Design, random);
                    Assert(next >= 0 && next < SculptureRules.Count(d) && next != v);
                }
                Assert(rules.Seconds == new[] { 24, 60, 81, 108 }[d]);
                Assert(rules.ShowModelCursor == (d == 0));
                Assert(masks.Add(rules.TargetCuts) && rules.Block.Count == rules.CellCount);
                if (d == 2 && v == 1)
                    Assert(rules.Columns == 23 && rules.Rows == 7 && rules.Demo.Length == 107);
                else Assert(rules.Columns == rules.Rows);
                Assert(rules.Judge(default).Tenths == 0 && rules.Judge(rules.Block).Tenths == 0);
                Assert(rules.Judge(rules.TargetCuts) == new SculptureRules.Verdict(1000, 0, 0, SculptureRules.Fault.None));
                Assert(rules.Demo.Length == rules.TargetCuts.Count);
                var a = default(StoneCuts);
                var b = default(StoneCuts);
                for (int j = 0; j < rules.Demo.Length; j++)
                {
                    if (j % 2 == 0) a |= StoneCuts.Cell(rules.Demo[j]);
                    else b |= StoneCuts.Cell(rules.Demo[j]);
                }
                Assert((a | b | a) == rules.TargetCuts && (b | a) == (a | b));
                Assert(rules.Judge(a | b | a).Tenths == 1000 && rules.Judge(b | a).Tenths == 1000);
                Assert(rules.Judge(a).Tenths < 750 && rules.Judge(b).Tenths < 750);
                int extra = Enumerable.Range(0, rules.CellCount).First(i => !rules.TargetCuts.Has(i));
                Assert(rules.Judge(a | b | StoneCuts.Cell(extra)) is { Excess: 1, Missed: 0, Tenths: < 1000 });
                if (rules.CellCount < 289) Assert(rules.Judge(rules.TargetCuts | StoneCuts.Cell(288)).Tenths == 1000);
                if (d == 1)
                {
                    foreach (int percent in new[] { 55, 84 })
                    {
                        var partial = rules.Demo.Take(rules.Demo.Length * percent / 100)
                            .Aggregate(default(StoneCuts), (sum, cell) => sum | StoneCuts.Cell(cell));
                        Assert(SculptureRules.Strikes(rules.Judge(partial).Tenths) == (percent == 55 ? 2 : 1));
                    }
                }
            }
        }
        // Cases that used to exceed the no-damage threshold despite losing
        // distinctive features. The original area score is a regression baseline.
        static void Damage(int tier, int variant, string name, Func<int, int, bool> change,
            bool remove, SculptureRules.Fault fault)
        {
            var rules = new SculptureRules(tier, variant);
            var cuts = default(StoneCuts);
            for (int i = 0; i < rules.CellCount; i++)
                if (change(i % rules.Columns, i / rules.Columns) ? remove : rules.TargetCuts.Has(i))
                    cuts |= StoneCuts.Cell(i);
            int wanted = rules.Demo.Length, keep = rules.Block.Count - wanted;
            int correct = (cuts & rules.TargetCuts).Count;
            int old = (1000 * correct * (keep - cuts.Count + correct) + wanted * keep / 2) / (wanted * keep);
            var judge = rules.Judge(cuts);
            Console.WriteLine($"Sculpture {name} {old} -> {judge.Tenths} ({judge.Structure})");
            Assert(old >= 750 && judge.Tenths is > 0 and < 750 && judge.Structure == fault);
        }
        const SculptureRules.Fault outline = SculptureRules.Fault.None,
            broken = SculptureRules.Fault.Body, hole = SculptureRules.Fault.Opening;
        Damage(0, 0, "blunt triangle", (_, y) => y <= 2, true, outline);
        Damage(0, 1, "hollow square", (x, y) => x is >= 3 and <= 5 && y is >= 3 and <= 5, true, outline);
        Damage(0, 1, "split square", (x, _) => x == 4, true, broken);
        Damage(0, 2, "pierced circle", (x, y) => x is >= 3 and <= 5 && y is >= 3 and <= 5, true, outline);
        Damage(0, 3, "missing eyes", (x, y) => x is 3 or 5 && y is 2 or 3, false, hole);
        Damage(1, 0, "joined rune", (x, y) => x == 5 && y == 5, false, broken);
        Damage(1, 1, "lost handle", (_, y) => y >= 7, true, outline);
        Damage(1, 2, "lost neck", (_, y) => y < 3, true, outline);
        Damage(2, 0, "no sockets", (x, y) => x is 3 or 4 or 8 or 9 && y is 3 or 4, false, hole);
        Damage(2, 1, "filled A", (x, y) => x == 6 && y == 2, false, hole);
        Damage(2, 1, "missing K", (x, _) => x < 4, true, broken);
        Damage(2, 1, "missing exclamation", (x, _) => x == 22, true, broken);
        Damage(3, 0, "blind mask", (x, y) => x is 7 or 8 && y is 6 or 7, false, hole);
        Damage(3, 1, "open ring", (x, y) => x < 4 && y == 8, true, hole);
        var square = new SculptureRules(0, 1);
        Assert(square.Judge(square.TargetCuts | StoneCuts.Cell(40)).Tenths is >= 750 and < 1000);
        Console.WriteLine("PASS Sculpture one-second dwell, reset, tiers, times, all 11 models, simultaneous cuts, penalties and exact verdict boundaries");
    }
}
