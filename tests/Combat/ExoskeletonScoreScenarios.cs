using BBT_STR.Combat;
using Score = BBT_STR.Combat.Patterns.DanmakuExoskeletonScore;
using Move = BBT_STR.Combat.Patterns.DanmakuExoskeletonScore.Move;
using Beat = BBT_STR.Combat.Patterns.DanmakuExoskeletonScore.Beat;
using Gait = BBT_STR.Combat.Patterns.DanmakuExoskeletonScore.Gait;

internal static class ExoskeletonScoreScenarios
{
    internal static void Run(Action<bool, string> check)
    {
        const int run = Score.SkitterId;
        const int launch = Score.MandiblesId;
        var sequence = new Score.Sequence();
        var first = sequence.Next(0, 3, 2, 1);
        var second = sequence.Next(1, 2, 1, 2);
        check(first.Scene == run && first.CarryFrames == 80 && first.Beats.All(b => b.Action != Move.Sling)
            && first.Beats.Any(b => b.Action == Move.Snag), "three roaches bring the rig and snag before launching");
        check(second.Scene == launch && second.CarryFrames == 0 && second.Beats[0].Action == Move.Sling,
            "a different survivor can reuse the rig");
        var pair = new Score.Sequence();
        check(!pair.Next(1, 2, 1, 5).HasRig && pair.Next(1, 2, 1, 6).CarryFrames == 34,
            "two survivors fill in a missing rig only at launch");
        var lone = sequence.Next(1, 1, 1, 3);
        check(!lone.HasRig && lone.Beats.All(b => b.Action != Move.Sling), "last survivor retires the launcher");
        check(Score.Create(launch, 1, 1, 1, 12, true).Beats[^1].Action == Move.Snag,
            "solo 106 releases a trapped leg");
        var reduced = new Score.Sequence();
        reduced.Next(0, 4, 3, 4);
        var solo = reduced.Next(1, 1, 1, 5);
        check(solo.ActorCount == 1 && !solo.HasRig && solo.Beats.Select(b => b.Action)
            .SequenceEqual(new[] { Move.Run, Move.Run, Move.Snag }), "after losing three bodies, retire the rig and keep the solo reprise");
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

        CheckMotion(check);
        var cases = 0;
        var seen = new HashSet<Move>();
        var gaits = new HashSet<Gait>();
        var slots = new HashSet<(Move, int, int)>();
        var contacts = new HashSet<float>();
        var repeats = false;
        var varied = false;
        var misses = 0;
        var wider = 0;
        for (var n = 1; n <= 4; n++)
        for (var d = 0; d <= 1; d++)
        foreach (var id in new[] {run, launch})
        foreach (var ready in new[] {false, true})
        for (var seed = 0; seed < 128; seed++)
        {
            var full = Score.Create(id, d, n, n, seed, ready);
            foreach (var b in full.Beats)
            {
                seen.Add(b.Action);
                if (b.Action == Move.Run) gaits.Add(b.RunStyle);
                if (b.Action == Move.Sling) contacts.Add(b.Pivot);
                else if (b.Action != Move.Run) slots.Add((b.Action, b.Lane, b.Shift));
            }
            var expected = id == launch && n >= 2 ? 1 : 0;
            var regular = full.Beats.Where(b => b.Action != Move.Sling).ToArray();
            for (var i = 1; i < regular.Length; i++)
            {
                var same = regular[i].Lane == regular[i-1].Lane;
                if (regular[i].Action == regular[i-1].Action && regular[i].Action != Move.Run)
                {
                    repeats |= same;
                    varied |= !same;
                }
                if (i > 1 && same && regular[i-2].Lane == regular[i].Lane)
                    check(false, "three consecutive entries from one lane");
            }
            if (full.ActorCount != n || full.Beats.Length != (n == 1 ? 3 : n == 2 ? 4 : 6)
                || full.Beats.Count(b => b.Action == Move.Sling) != expected
                || full.Beats.Select(b => b.Actor).Distinct().Count() != n
                || full.Beats.Take(n).Select(b => b.Action).Distinct().Count() != n
                || full.Beats.Any(b => b.Warning < 14 || b.Destination is < 0 or > 2 || b.End >= full.Duration)
                || regular.Any(b => b.Warning != 16 - 2*d || b.At(b.Active).Y != b.Destination)
                || regular.Zip(regular.Skip(1)).Any(p => p.First.End > p.Second.Fire)
                || full.CarryFrames > 0 && full.Beats.First(b => b.Actor == full.Carrier).Start < full.CarryFrames
                || full.CarryFrames == Score.FullCarry && regular[1].Action != Move.Snag
                || n >= 3 && full.Duration is < 165 or > 218)
                check(false, $"actor, timing or launch invariant failed: {id}/{d} n={n} seed={seed}");

            foreach (var actor in regular.GroupBy(b => b.Actor))
            foreach (var (leaving, entering) in actor.Zip(actor.Skip(1)))
            {
                var exit = leaving.At(leaving.Active);
                var lip = entering.At(0);
                if (entering.Start < leaving.End + Score.ExitFrames || Math.Abs(exit.X - lip.X) > .001f)
                    check(false, $"actor {actor.Key} overlaps its next wind-up: {id}/{d} n={n} seed={seed}");
            }

            if (expected == 1)
            {
                var e = full.Beats[0];
                if (e.Warning != 24 || e.Active != 96 || e.At(12).Y != 2 || e.At(36).Y != 0 || e.At(60).Y != 2 || e.At(84).Y != 0)
                    check(false, "sling misses a rail contact");
            }
            var central30 = HasRoute(full, 1);
            var central60 = HasRoute(full, 2);
            if (!central30 || !central60) wider++;
            if ((!central30 && !WideRoute(full, 1)) || (!central60 && !WideRoute(full, 2)))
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
        check(cases == 10240 && seen.Count == 5 && gaits.Count == 3, "10,240 casts cover roles, gaits, owners, difficulties and prop states");
        check(repeats && varied && slots.Count == 30 && contacts.Count == 17,
            "moving roles can repeat or change entry, with all five offsets on both rails and seventeen launch angles");
        check(wider < 41, $"{4096 - wider}/4096 samples allow a central route at both rates, {wider} need a wider slide");
        check(misses == 0, $"4,096 sampled patterns have routes at 30 and 60 Hz ({misses} failures)");
    }

    private static void CheckMotion(Action<bool, string> check)
    {
        var run = new Beat(0, 0, Move.Run, false, 1, 0, 16, 28, .42f, Gait.Brake);
        check(Score.PlaybackRate == .5f && Score.ChargeFrames / Score.FramesPerSecond == 1.6f
            && Score.SlingFrames / Score.FramesPerSecond == 6.4f, "the local score runs at half speed");
        check(!run.OnStage(-.1f) && run.OnStage(0) && run.OnStage(run.Fire)
            && run.OnStage(run.End + Score.ExitFrames - .01f) && !run.OnStage(run.End + Score.ExitFrames),
            "ordinary bodies are only on stage for their wind-up, pass and exit");
        check(Score.SetDown - Score.Fetch == 40 && Score.Pluck > Score.SetDown && Score.Pluck < Score.FullCarry,
            "carry for forty frames before setting down and testing the strand");
        var reverse = run with { RunStyle = Gait.Reverse };
        check(run.At(11) == run.At(16) && run.At(18).X > run.Pivot && reverse.At(18).X < run.Pivot
            && reverse.At(28).X < 0, "braking stops the body and the two exits diverge");
        var drop = run with { Action = Move.Drop };
        check(drop.At(8).X < drop.GripX && drop.At(15).X > drop.GripX && drop.At(12).Y > 1
            && drop.At(21).Y == 2 && drop.At(22).Y > 2,
            "swing about the foot before falling and compressing the next rail");
        var fly = run with { Action = Move.Fly };
        var snag = run with { Action = Move.Snag };
        check(fly.At(15).Y < snag.At(15).Y && snag.At(9).X == snag.At(16).X && snag.At(16).Y < 1
            && snag.At(23).Y == 0 && snag.At(23).X < 1, "snag catches, pulls, then releases into a glide");
        var sling = run with { Action = Move.Sling, Active = 96, Warning = 24, Pivot = .66f };
        var xs = Enumerable.Range(0, 193).Select(i => sling.At(i * .5f).X).ToArray();
        var changes = xs.Zip(xs.Skip(1), (a, b) => Math.Sign(b - a)).Where(v => v != 0).ToArray();
        check(changes.Zip(changes.Skip(1)).Count(p => p.First != p.Second) == 1
            && sling.At(0).Y == Score.LaunchY && sling.At(96).Y < 0 && xs[^1] < 0,
            "one side-wall reversal and an upward exit");
        foreach (var (motion, joints) in new (Beat, float[])[]
        {
            (run, [11, 16]), (reverse, [11, 16]), (drop, [8, 15, 21]),
            (fly, [6, 11, 21]), (snag, [9, 16, 17.5f, 23]), (sling, [12, 36, 60, 84])
        })
        {
            check(Enumerable.Range(-2, 5).All(offset =>
            {
                var shifted = motion with { Shift = motion.Action is Move.Run or Move.Sling ? 0 : offset };
                return joints.All(joint => ContinuousVelocity(shifted, joint + shifted.Shift));
            }), $"{motion.Action} preserves velocity across contacts, releases and landings");
        }
        check(drop.At(20).Y - drop.At(19).Y > drop.At(17).Y - drop.At(16).Y
            && fly.At(19).Y < fly.Destination && snag.At(22).Y < snag.Destination,
            "fall accelerates and both upward paths coast over the destination before settling");
        foreach (var b in new[] {run, reverse, drop, fly, snag, sling})
        {
            var mirrored = b with { Mirror = true };
            check(Enumerable.Range(0, b.Active * 4).All(i =>
            {
                var t = i * .25f;
                var p = b.At(t);
                var q = b.At(t + .25f);
                var m = mirrored.At(t);
                return Math.Abs(p.X + m.X - 1) < .00001f && p.Y == m.Y
                    && Math.Abs(p.X - q.X) < .022f && Math.Abs(p.Y - q.Y) < .085f;
            }), $"{b.Action} has no teleport at a pose change and mirrors exactly");
        }
    }

    // Compare incoming and outgoing velocities in arena pixels per authored frame.
    private static bool ContinuousVelocity(Beat b, float t)
    {
        const float dt = 1f / 256;
        var before = b.At(t - dt);
        var at = b.At(t);
        var after = b.At(t + dt);
        return Math.Abs(after.X - 2 * at.X + before.X) * 336 / dt < .5f
            && Math.Abs(after.Y - 2 * at.Y + before.Y) * 133 / dt < .5f;
    }

    private static bool HasRoute(Score score, int rate) =>
        Route(score, .50f, rate) || Route(score, .37f, rate) || Route(score, .63f, rate);

    private static bool WideRoute(Score score, int rate) =>
        Route(score, .25f, rate) || Route(score, .75f, rate);

    // Sample the half-speed score at real 30 and 60 Hz. Only the actors slow down.
    // Test a conservative subset of legal routes: first slide horizontally from the centre
    // while no hazard is active. Then stay or take a complete adjacent hop, with one tick
    // of settling time between inputs. No invulnerability is assumed during a hop.
    private static bool Route(Score score, float x, int rate)
    {
        var steps = 3 * rate;
        const float gap = 336f * 56f / 142f;
        var dy = DanmakuPurpleSoulMotion.RailsSwapPxPerSec / (30 * rate * 56);
        var samples = (int)(30 * rate / Score.FramesPerSecond);
        var end = score.Duration * samples;
        Span<int> mask = stackalloc int[end + steps + 2];
        mask.Clear();
        foreach (var b in score.Beats)
        for (var t = 0; t < samples * b.Active; t++)
        {
            var pos = b.At((float)t / samples);
            var tick = b.Fire * samples + t;
            var slide = 10f * tick / rate / 336f;
            var soulX = .5f + Math.Clamp(x - .5f, -slide, slide);
            if (Math.Abs(pos.X - soulX) * 336f > 31f) continue;
            // Three rail bits, then intermediate positions for each of the four directed hops.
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

        int HopBit(int row, int dir, int j) =>
            1 << (3 + (row * 2 - (dir < 0 ? 1 : 0)) * (steps - 1) + j - 1);
    }
}
