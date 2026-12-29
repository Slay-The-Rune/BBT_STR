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
                Assert(rules.Seconds == new[] { 21, 36, 51, 75 }[d]);
                Assert(masks.Add(rules.TargetCuts) && rules.Block.Count == rules.Side * rules.Side);
                Assert(rules.Score(default) == 0 && rules.Score(rules.Block) == 0 && rules.Score(rules.TargetCuts) == 1000);
                Assert(rules.Demo.Length == rules.TargetCuts.Count);
                var a = default(StoneCuts);
                var b = default(StoneCuts);
                for (int j = 0; j < rules.Demo.Length; j++)
                {
                    if (j % 2 == 0) a |= StoneCuts.Cell(rules.Demo[j]);
                    else b |= StoneCuts.Cell(rules.Demo[j]);
                }
                Assert((a | b | a) == rules.TargetCuts && (b | a) == (a | b));
                Assert(rules.Score(a) + rules.Score(b) == 1000);
                int extra = Enumerable.Range(0, rules.Side * rules.Side).First(i => !rules.TargetCuts.Has(i));
                Assert(rules.Score(a | b | StoneCuts.Cell(extra)) < 1000);
            }
        }
        Console.WriteLine("PASS Sculpture tiers, times, all 11 models, simultaneous cuts, penalties and exact verdict boundaries");
    }
}
