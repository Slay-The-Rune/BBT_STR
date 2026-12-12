using BBT_STR.Combat.Patterns;
using Godot;

internal static class MyteScenarios
{
    internal static void Run(Action<bool, string> check)
    {
        var box = new Vector2(336f, 336f);
        foreach (var salt in new[] { 0, 1, 2, 7 })
        {
            var suckFirst = DanmakuMytePlan.SuckSide("first", salt);
            var suckSecond = DanmakuMytePlan.SuckSide("second", salt);
            var biteFirst = DanmakuMytePlan.BiteSide("first", salt);
            var biteSecond = DanmakuMytePlan.BiteSide("second", salt);
            check(suckFirst != suckSecond, $"salt {salt} puts the two suck mouths on opposite walls");
            check(biteFirst != biteSecond, $"salt {salt} puts the two bites on opposite walls");
            check(DanmakuMytePlan.Horizontal(suckFirst) && !DanmakuMytePlan.Horizontal(biteFirst),
                $"salt {salt} keeps suck horizontal and bite vertical");
            check(suckFirst != biteFirst && suckFirst != biteSecond && suckSecond != biteFirst && suckSecond != biteSecond,
                $"salt {salt} never parks a bite on a suck wall");
            check(DanmakuMytePlan.Opposite(suckFirst) == suckSecond, $"salt {salt} mirrors the suck pair");
        }

        check(DanmakuMytePlan.SuckSide(null, 0) == DanmakuMyteSide.Left, "a mite without a slot uses the first perch");
        check(Mathf.IsEqualApprox(DanmakuMytePlan.Suction(0.2f, false), 110f), "base suck is a steady 110 px/s");
        check(Mathf.IsEqualApprox(DanmakuMytePlan.Suction(0.2f, true), 110f), "the pulse starts at the steady pull");
        check(Mathf.IsEqualApprox(DanmakuMytePlan.Suction(0.8f, true), 155f), "the pulse spikes to 155 px/s");
        check(Mathf.IsEqualApprox(DanmakuMytePlan.Suction(2.7f, true), 0f), "the side swap spends 0.45s with the wind off");
        check(Mathf.IsEqualApprox(DanmakuMytePlan.Suction(3.1f, true), 110f), "suction returns after the warning");
        check(DanmakuMytePlan.Signed(110f, DanmakuMyteSide.Right) > 0f
            && DanmakuMytePlan.Signed(110f, DanmakuMyteSide.Left) < 0f, "the pull points at the mouth");
        check(Mathf.IsEqualApprox(DanmakuMytePlan.NetAgainstWind(110f), 190f), "holding against 110 px/s leaves about 190 px/s");
        check(Mathf.IsEqualApprox(DanmakuMytePlan.NetAgainstWind(155f), 145f), "holding against the pulse leaves about 145 px/s");

        var stepped = DanmakuMytePlan.Step(new Vector2(10f, 20f), new Vector2(40f, -8f), 110f, 0.5f);
        check(Mathf.IsEqualApprox(stepped.X, 85f) && Mathf.IsEqualApprox(stepped.Y, 16f),
            "wind adds to a bubble's own velocity");
        var thrown = DanmakuMytePlan.ThrowVelocity(Vector2.Zero, new Vector2(400f, 0f));
        check(Mathf.IsEqualApprox(thrown.Length(), DanmakuMytePlan.BubbleSpeedCap), "a long spit stays slow enough for the wind to bend it");

        var farMouth = new Vector2(830f, -95f);
        var target = new Vector2(132f, 180f);
        var flight = DanmakuMytePlan.BubbleFlight;
        var first = DanmakuMytePlan.BubblePosition(farMouth, target, 0f, 0f, box);
        var apex = DanmakuMytePlan.BubblePosition(farMouth, target, flight * 0.5f, 0f, box);
        var landing = DanmakuMytePlan.BubblePosition(farMouth, target, flight, 0f, box);
        check(first.IsEqualApprox(farMouth) && landing.IsEqualApprox(target),
            "a bubble from the far monster reaches its intended pool rather than snapping to a corner");
        check(apex.X < box.X && apex.Y < target.Y - 40f, "the lob enters the frame before dropping into its pool");
        var pushed = DanmakuMytePlan.BubblePosition(farMouth, target, flight, 55f, box);
        var edge = DanmakuMytePlan.BubblePosition(farMouth, target, flight, -190f, box);
        check(Mathf.IsEqualApprox(pushed.X, target.X + 55f) && Mathf.IsEqualApprox(edge.X, DanmakuMytePlan.PuddleRadius),
            "the visible burst stays on the final wind-bent bubble even when it reaches a wall");

        var leftArc = DanmakuMytePlan.MouthArc(true);
        var rightArc = DanmakuMytePlan.MouthArc(false);
        check(leftArc.All(p => p.X >= -0.001f) && rightArc.All(p => p.X <= 0.001f),
            "both mouth warnings face into the playfield");
        check(leftArc.Concat(rightArc).All(p => Mathf.IsEqualApprox(p.Length(), DanmakuMytePlan.MouthRadius)),
            "the warning outline coincides with the mouth collision radius");

        var budget = new DanmakuMytePlan.ToxicBudget();
        check(budget.TryGrant(1, 10, 0) && !budget.TryGrant(1, 10, 100) && budget.TryGrant(1, 10, 450),
            "one mite can feed a player twice, with 0.45s between cards");
        check(!budget.TryGrant(1, 10, 900), "the third card in the same cast is refused");
        check(budget.TryGrant(1, 11, 0) && budget.TryGrant(2, 10, 0), "the cap is per mite and per player");
        check(!budget.AllowRepeat(1, 10, 900) && budget.AllowRepeat(1, 11, 450),
            "a full player stays sealed and the other opens again after the debounce");

        var queued = new DanmakuMytePlan.ToxicBudget();
        var pending = queued.Pending(2);
        pending.Add(42);
        queued.Reopen(2, 42, 1000);
        check(pending.Contains(42), "a second contact cannot slip through while the first is in the action queue");
        check(queued.TryGrant(2, 42, 1010, replay: true), "the first confirmed toxic contact is replayed");
        queued.Reopen(2, 42, 1459);
        check(pending.Contains(42), "all toxic projectiles from a single mite share the debounce interval");
        queued.Reopen(2, 42, 1460);
        check(!pending.Contains(42), "the local owner can submit a second contact after the debounce");
        var peer = new DanmakuMytePlan.ToxicBudget();
        check(peer.TryGrant(2, 42, 2300, replay: true) && peer.TryGrant(2, 42, 2301, replay: true)
            && !peer.TryGrant(2, 42, 3000, replay: true), "a remote peer replays batched hits without timing them again");
        queued.ClearMite(2);
        check(queued.TryGrant(2, 42, 1461) && queued.Pending(2).Count == 0, "a fresh cast resets both the cap and pending hits");

        var basic = DanmakuMytePlan.BiteStrikes(false);
        var reinforced = DanmakuMytePlan.BiteStrikes(true);
        check(basic.Length == 2 && basic.All(strike => !strike.Rebound && strike.LockSeconds == 0.50f),
            "base bite is two 0.50s locks");
        check(reinforced.Length == 4 && reinforced[1].Rebound && reinforced[3].Rebound
            && reinforced[1].LockSeconds == 0.38f && reinforced[0].LockSeconds == 0.50f,
            "reinforced bite rebounds with a 0.38s lock");

        var debris = DanmakuMytePlan.DebrisTimes(true, 7);
        check(debris.Length is >= 6 and <= 8 && debris.All(time => DanmakuMytePlan.DebrisDuringSuction(time, true)),
            "debris is scheduled while the wind is actually blowing");
        check(debris.Zip(debris.Skip(1)).All(pair => pair.Second > pair.First), "debris times stay in order");

        foreach (var reinforcedWind in new[] { false, true })
        {
            var last = DanmakuMytePlan.DebrisTimes(reinforcedWind, 8)[^1];
            var end = reinforcedWind ? DanmakuMytePlan.SuckReinforcedDuration : DanmakuMytePlan.SuckDuration;
            var remaining = 372f;
            for (var time = last; time < end; time += 1f / 60f)
                remaining -= DanmakuMytePlan.DebrisSpeed(DanmakuMytePlan.Suction(time, reinforcedWind), remaining, 360f) / 60f;
            check(remaining <= 0f, "the last wind-borne shard reaches the mouth before the field shuts down");
        }

        var left = DanmakuMytePlan.Perch(box, DanmakuMyteSide.Left, 120f, 64f);
        var right = DanmakuMytePlan.Perch(box, DanmakuMyteSide.Right, 999f, 64f);
        check(left.X < 0f && right.X > box.X && Mathf.IsEqualApprox(right.Y, box.Y), "perches sit outside the frame");

        Vector2[] trips =
        [
            new(500f, 180f), new(-64f, 40f),
            new(-72f, 100f), new(408f, 220f),
            new(180f, -72f), new(180f, 400f),
            new(400f, 400f), new(-40f, -40f),
        ];
        for (var i = 0; i < trips.Length; i += 2)
        {
            var route = DanmakuMytePlan.OutsideRoute(trips[i], trips[i + 1], box, 64f);
            var clear = true;
            for (var segment = 1; segment < route.Length; segment++)
                clear &= !DanmakuMytePlan.CrossesBox(route[segment - 1], route[segment], box);
            check(clear, $"the crawl from {trips[i]} to {trips[i + 1]} stays outside the box");
        }

        var equalSpeed = new Vector2[] { new(0f, 0f), new(0f, 0f), new(0f, 10f), new(0f, 100f), new(0f, 100f) };
        check(DanmakuMytePlan.Sample(equalSpeed, 0.5f).IsEqualApprox(new Vector2(0f, 50f)),
            "route sampling ignores repeated points and uses travelled distance");
        var along = DanmakuMytePlan.OutsideRoute(new Vector2(-72f, 20f), new Vector2(-72f, 200f), box, 64f);
        check(along.Length == 2, "a crawl that already misses the box stays a straight line");
    }
}
