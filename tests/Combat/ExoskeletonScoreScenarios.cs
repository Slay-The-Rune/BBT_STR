using BBT_STR.Combat.Patterns;

internal static class ExoskeletonScoreScenarios
{
    internal static void Run(Action<bool, string> check)
    {
        const int skitter = DanmakuExoskeletonScore.SkitterId;
        const int bite = DanmakuExoskeletonScore.MandiblesId;
        var opening = DanmakuExoskeletonScore.Create(0, 4, 19, [skitter, bite, skitter]);
        var replay = DanmakuExoskeletonScore.Create(0, 4, 19, [skitter, bite, skitter]);
        check(opening.Beats.Select(Signature).SequenceEqual(replay.Beats.Select(Signature)), "same seed yields the same score");
        check(opening.Beats.Take(3).Select(b => b.Attacker).SequenceEqual(new[] { 0, 1, 2 }), "all opening attackers start in slot order");
        check(opening.Beats.Count(b => b.Wing) == 1, "rail chorus ends its charge sequence with one wing cover");

        var solo = DanmakuExoskeletonScore.Create(1, 1, 19, [bite]);
        var withBuffingPeer = DanmakuExoskeletonScore.Create(1, 2, 19, [bite]);
        check(solo.Beats.Length > withBuffingPeer.Beats.Length, "only the final enraged survivor gets the solo encore");
        var gridSolo = DanmakuExoskeletonScore.Create(1, 1, 19, [skitter]);
        var gridGroup = DanmakuExoskeletonScore.Create(1, 3, 19, [skitter, skitter, skitter]);
        check(gridSolo.Beats[1].Start < gridGroup.Beats[1].Start, "last survivor attacks with a faster cadence");
        check(gridSolo.Beats.Any(b => b.Paths.Any(p => p.Length == 3)), "grid charge score includes a right-angle turn");

        var checkedScores = 0;
        for (var count = 1; count <= 4; count++)
        for (var composition = 0; composition < 1 << count; composition++)
        for (var seed = 0; seed < 24; seed++)
        {
            var attacks = Enumerable.Range(0, count).Select(i => (composition & (1 << i)) == 0 ? skitter : bite).ToArray();
            foreach (var difficulty in new[] { 0, 1 })
            {
                var score = DanmakuExoskeletonScore.Create(difficulty, count, seed, attacks);
                var withinBudget = count < 3 || score.Duration is >= 5.5f and <= 6.5f;
                var disjoint = score.Beats.Zip(score.Beats.Skip(1))
                    .All(pair => pair.First.Start + pair.First.Warning + pair.First.Active <= pair.Second.Start + 0.0001f);
                var safe = score.Beats.All(beat => difficulty == 0 ? beat.Danger is > 0 and < 0b111 : HasGridEscape(beat.Danger));
                var followsIntent = score.Beats.All(beat => beat.Bite == (attacks[beat.Attacker] == bite));
                if (!withinBudget || !disjoint || !safe || !followsIntent)
                    check(false, $"score timing, intent and escape failed at d={difficulty}, seed={seed}, attacks={string.Join(',', attacks)}");
                checkedScores++;
            }
        }
        check(checkedScores == 1440, "all generated scores fit timing, intent and escape constraints");
    }

    private static string Signature(DanmakuExoskeletonScore.Beat beat) =>
        $"{beat.Attacker}/{beat.Danger}/{beat.Start}/{string.Join('|', beat.Paths.Select(p => string.Join(',', p)))}";

    private static bool HasGridEscape(int danger)
    {
        bool Safe(int x, int y) => x is >= 0 and < 4 && y is >= 0 and < 4 && (danger & (1 << (y * 4 + x))) == 0;
        for (var y = 0; y < 4; y++)
        for (var x = 0; x < 4; x++)
            if (!Safe(x, y) && !Safe(x - 1, y) && !Safe(x + 1, y) && !Safe(x, y - 1) && !Safe(x, y + 1))
                return false;
        return true;
    }
}
