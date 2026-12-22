using BBT_STR.Combat;
using Score = BBT_STR.Combat.Patterns.DanmakuExoskeletonScore;
using Move = BBT_STR.Combat.Patterns.DanmakuExoskeletonScore.Move;

internal static class ExoskeletonScoreScenarios
{
    internal static void Run(Action<bool, string> check)
    {
        const int run = Score.SkitterId;
        const int launch = Score.MandiblesId;
        var sequence = new Score.Sequence();
        var first = sequence.Next(0, 3, 2, 1);
        var second = sequence.Next(1, 2, 1, 2);
        check(first.Scene == run && first.CarryFrames == 52 && first.Beats.All(b => b.Action != Move.Sling)
            && first.Beats.Any(b => b.Action == Move.Snag), "three roaches bring the rig and snag before launching");
        check(second.Scene == launch && second.CarryFrames == 0 && second.Beats[0].Action == Move.Sling,
            "a different survivor can reuse the rig");
        var pair = new Score.Sequence();
        check(!pair.Next(1, 2, 1, 5).HasRig && pair.Next(1, 2, 1, 6).CarryFrames == 20,
            "two survivors fill in a missing rig only at launch");
        var lone = sequence.Next(1, 1, 1, 3);
        check(!lone.HasRig && lone.Beats.All(b => b.Action != Move.Sling), "last survivor retires the launcher");
        check(Score.Create(launch, 1, 1, 1, 12, true).Beats[^1].Action == Move.Snag,
            "solo 106 releases a trapped leg");
        var history = Enumerable.Range(1, 400).Select(i => sequence.Next(i % 2, 1, 1, i).Scene).ToArray();
        check(Enumerable.Range(2, history.Length - 2).All(i => history[i] != history[i-1] || history[i] != history[i-2]),
            "the random bag never plays a third identical scene");

        var saved = DanmakuDebugOverride.Pending;
        foreach (var scene in new[] {run, launch})
        foreach (var d in new[] {0, 1})
        {
            DanmakuDebugOverride.Pending = (scene, d);
            DanmakuDebugOverride.OnDanmakuPhaseEntering();
            var cfg = DanmakuArenaOpenSetup.Capture(DanmakuArenaOpenConfig.Default);
            check(cfg.SoulColor == DanmakuSoulColor.Purple && cfg.PurpleMode == DanmakuPurpleSoulMode.Rails,
                $"preview {scene}/{d} stays on rails");
        }
        DanmakuDebugOverride.Pending = null;
        DanmakuDebugOverride.OnDanmakuPhaseEntering();
        DanmakuDebugOverride.Pending = saved;

        var cases = 0;
        var seen = new HashSet<Move>();
        var misses = 0;
        for (var n = 1; n <= 4; n++)
        for (var d = 0; d <= 1; d++)
        foreach (var id in new[] {run, launch})
        foreach (var ready in new[] {false, true})
        for (var seed = 0; seed < 128; seed++)
        {
            var full = Score.Create(id, d, n, n, seed, ready);
            foreach (var b in full.Beats) seen.Add(b.Action);
            var expected = id == launch && n >= 2 ? 1 : 0;
            if (full.Beats.Count(b => b.Action == Move.Sling) != expected
                || full.Beats.Select(b => b.Actor).Distinct().Count() != n
                || full.Beats.Take(n).Select(b => b.Action).Distinct().Count() != n
                || full.Beats.Any(b => b.Warning < 14 || b.Destination is < 0 or > 2 || b.End >= full.Duration)
                || n >= 3 && full.Duration is < 165 or > 195)
                check(false, $"actor, timing or launch invariant failed: {id}/{d} n={n} seed={seed}");

            if (expected == 1)
            {
                var e = full.Beats[0];
                if (e.At(12).Y != 2 || e.At(36).Y != 0 || e.At(60).Y != 2 || e.At(84).Y != 0)
                    check(false, "sling misses a rail contact");
            }
            if (!Route(full, .50f) && !Route(full, .37f) && !Route(full, .63f))
            {
                if (misses++ < 3) Console.WriteLine($"blocked {id}/{d} n={n} seed={seed} ready={ready}");
            }
            for (var owners = 1; owners <= n; owners++)
            {
                var sample = Score.Create(id, d, n, owners, seed, ready);
                var replay = Score.Create(id, d, n, owners, seed, ready);
                if (!sample.Beats.SequenceEqual(replay.Beats)
                    || !sample.Beats.Select(b => b.Owner).Distinct().Order().SequenceEqual(Enumerable.Range(0, owners))
                    || !sample.Beats.Select(b => b with {Owner = b.Actor}).SequenceEqual(full.Beats))
                    check(false, $"owner or replay invariant failed: {id}/{d} n={n} seed={seed}");
                cases++;
            }
        }
        check(cases == 10240 && seen.Count == 5, "10,240 casts cover all roles, owners, both difficulties and prop states");
        check(misses == 0, $"4,096 sampled patterns have a route through the moving bodies ({misses} failures)");
    }

    // Two samples per 30 Hz score frame. 336 px interior, 16 px soul and 34 x 24 px bug.
    // Test a conservative subset of legal routes: first slide horizontally from the centre
    // while no hazard is active. Then stay or take a complete adjacent hop, with one tick
    // of settling time between inputs. No invulnerability is assumed during a hop.
    private static bool Route(Score score, float x)
    {
        const int steps = 6;
        const float gap = 336f * 56f / 142f;
        const float dy = 10f / 56f;
        var end = score.Duration * 2;
        Span<int> mask = stackalloc int[end + steps + 2];
        mask.Clear();
        foreach (var b in score.Beats)
        for (var t = 0; t < 2 * b.Active; t++)
        {
            var pos = b.At(t * .5f);
            var tick = b.Fire * 2 + t;
            var soulX = .5f + Math.Clamp(x - .5f, -5f * tick / 336f, 5f * tick / 336f);
            if (Math.Abs(pos.X - soulX) * 336f > 31f) continue;
            // Three rail bits, then five intermediate positions for each of the four directed hops.
            for (var rail = 0; rail < 3; rail++)
            {
                if (Math.Abs(pos.Y - rail) * gap <= 26f)
                    mask[tick] |= 1 << rail;
                for (var dir = -1; dir <= 1; dir += 2)
                {
                    if (rail + dir is < 0 or > 2) continue;
                    for (var j = 1; j < steps; j++)
                        if (Math.Abs(pos.Y - (rail + dir * j * dy)) * gap <= 26f)
                            mask[tick] |= HopBit(rail, dir, j);
                }
            }
        }

        Span<int> reach = stackalloc int[end + steps + 2];
        reach.Clear();
        reach[0] = 2;
        for (var t = 0; t < end; t++)
        for (var rail = 0; rail < 3; rail++)
        {
            var bit = 1 << rail;
            if ((reach[t] & bit) == 0) continue;
            if ((mask[t+1] & bit) == 0) reach[t+1] |= bit;
            for (var dir = -1; dir <= 1; dir += 2)
            {
                var next = rail + dir;
                if (next is < 0 or > 2) continue;
                if (((mask[t+steps] | mask[t+steps+1]) & (1 << next)) != 0) continue;
                var clear = true;
                for (var j = 1; j < steps; j++)
                    if ((mask[t+j] & HopBit(rail, dir, j)) != 0) clear = false;
                if (clear) reach[t+steps+1] |= 1 << next;
            }
        }
        return reach[end] != 0;

        static int HopBit(int row, int dir, int j) =>
            1 << (3 + (row * 2 - (dir < 0 ? 1 : 0)) * (steps - 1) + j - 1);
    }
}
