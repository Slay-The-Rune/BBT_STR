using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using Godot;

internal static class SlumberingBeetleScenarios
{
    internal static void Run(Action<bool, string> check)
    {
        var ratio = DanmakuSlumberingBeetlePlan.ScaleRatio;
        var smear = DanmakuSlumberingBeetlePlan.SmearDiameter();
        var core = DanmakuSlumberingBeetlePlan.CollisionDiameter;
        check(ratio >= 0.38f && ratio <= 0.40f, $"curled scale is 38%–40% of 0.30 (actual {ratio:P1})");
        check(smear >= 118f && smear <= 122f, $"curled smear diameter stays near 120px (actual {smear:F1})");
        check(core >= 92f && core <= 96f, "collision core is 92–96px");
        check(DanmakuSlumberingBeetlePlan.BallGraze == 3f,
            "the ball grazes for 3");
        check(DanmakuSlumberingBeetlePlan.CrowdedPush < DanmakuSlumberingBeetlePlan.OpenPush
            && DanmakuSlumberingBeetlePlan.CrowdedPush <= 12f,
            "a crowded breath pushes less than an open one");

        var box = new Vector2(336f, 336f);
        var full = DanmakuSlumberingBeetlePlan.BoxPolygon(box);
        for (var seed = 1; seed <= 24; seed++)
        {
            var attack = DanmakuSlumberingBeetlePlan.PlanCuts(full, box, new Random(seed));
            check(attack.BothSafe, $"seed {seed} keeps a >=90px lane on both cuts ({attack.FirstClearance:F0}, {attack.SecondClearance:F0})");
            check(attack.Staggered, $"seed {seed} staggers the second cut off the first track");
            var first = DanmakuSlumberingBeetlePlan.Aim(full, box, attack.First, new Vector2(116, 144));
            var second = DanmakuSlumberingBeetlePlan.Aim(full, box, attack.Second, new Vector2(226, 98));
            check(first.Horizontal != second.Horizontal && first.Track == (first.Horizontal ? 144 : 116)
                && second.Track == (second.Horizontal ? 98 : 226),
                $"seed {seed} re-aims the second roll across the updated target on the other axis");
            check(Outside(attack.First.From, box) && Outside(attack.First.To, box), $"seed {seed} starts and ends the first cut outside the box");
        }

        var tight = DanmakuSlumberingBeetlePlan.BoxPolygon(new Vector2(160f, 160f));
        var cramped = DanmakuSlumberingBeetlePlan.PlanCuts(tight, new Vector2(160f, 160f), new Random(4));
        check(!cramped.BothSafe && cramped.FirstClearance < 90f && cramped.SecondClearance < 90f,
            $"a 160px box cannot offer a 90px lane ({cramped.FirstClearance:F0}, {cramped.SecondClearance:F0})");

        Vector2[] notch =
        [
            new(0f, 0f),
            new(336f, 0f),
            new(336f, 200f),
            new(220f, 200f),
            new(220f, 336f),
            new(0f, 336f),
        ];
        var chewed = DanmakuSlumberingBeetlePlan.PlanCuts(notch, box, new Random(9));
        check(chewed.BothSafe, $"a corner notch still leaves a safe lane ({chewed.FirstClearance:F0}, {chewed.SecondClearance:F0})");

        var cut = DanmakuSlumberingBeetlePlan.MakeCut(box, horizontal: true, 160f, positive: true);
        var entry = DanmakuSlumberingBeetlePlan.PointOnPerimeter(box, cut.EntryDistance);
        var exit = DanmakuSlumberingBeetlePlan.PointOnPerimeter(box, cut.ExitDistance);
        check(entry.DistanceTo(cut.From) < 0.6f && exit.DistanceTo(cut.To) < 0.6f, "perimeter distance round-trips to the cut ends");
        check(cut.From.X < 0f && cut.To.X > box.X, "a rightward cut runs from the left outer edge to the right outer edge");
        check(DanmakuSlumberingBeetlePlan.Inward(cut).Dot(Vector2.Left) > 0.9f, "impact sparks point back into the box");
        var origin = DanmakuSlumberingBeetlePlan.ImpactPoint(full, box, cut);
        check(origin.X > 0f && origin.X < box.X && Mathf.Abs(origin.Y - 160f) < 1f, "impact flash sits inside the box on the cut");
        foreach (var horizontal in new[] { true, false })
        foreach (var positive in new[] { true, false })
        {
            var directed = DanmakuSlumberingBeetlePlan.MakeCut(box, horizontal, 144f, positive);
            var (startPoint, endPoint) = DanmakuSlumberingBeetlePlan.InteriorSegment(directed, box);
            var remote = DanmakuSlumberingBeetlePlan.FromImpactEdge(box, (endPoint / box) * box);
            check(remote.From.DistanceTo(directed.From) < 0.01f && remote.To.DistanceTo(directed.To) < 0.01f,
                "the normalized host warning preserves the roll direction and track");
            check((endPoint - startPoint).Normalized().Dot((directed.To - directed.From).Normalized()) > 0.999f
                && endPoint == DanmakuSlumberingBeetlePlan.ImpactEdge(directed, box),
                "preview chevrons lead to the actual impact edge on all four sides");
        }

        var cornerHit = DanmakuSlumberingBeetlePlan.MakeCut(box, true, 248f, true);
        var inset = DanmakuSlumberingBeetlePlan.ImpactPoint(notch, box, cornerHit);
        check(inset.X <= 207f && inset.X >= 196f, "a deep missing corner keeps the impact flash inside its new edge");
        Vector2[] tooth =
        [
            new(0f, 0f), new(336f, 0f), new(336f, 336f), new(0f, 336f),
            new(0f, 200f), new(100f, 200f), new(100f, 160f), new(0f, 160f),
        ];
        var narrow = DanmakuSlumberingBeetlePlan.Measure(tooth, box, true, 110f);
        check(!narrow.Safe && narrow.Clearance < 70f, "a tooth between the cut and the far wall interrupts the escape lane");

        Vector2[] fourNotches =
        [
            new(0, 0), new(130, 0), new(130, 124), new(206, 124), new(206, 0),
            new(336, 0), new(336, 130), new(212, 130), new(212, 206), new(336, 206),
            new(336, 336), new(206, 336), new(206, 212), new(130, 212), new(130, 336),
            new(0, 336), new(0, 206), new(124, 206), new(124, 130), new(0, 130),
        ];
        var pockets = DanmakuSlumberingBeetlePlan.PlanCuts(fourNotches, box, new Random(9));
        check(pockets.BothSafe && pockets.Staggered && pockets.FirstClearance == 90f,
            "when all through lanes are pinched, both cuts preserve at least a 90x90 corner pocket");
        var narrowAim = DanmakuSlumberingBeetlePlan.Aim(fourNotches, box, pockets.First, box * 0.5f);
        check(narrowAim.Track == 168f, "the rolling beetle can target the central crossing while a corner refuge remains");
        var tightAim = DanmakuSlumberingBeetlePlan.Aim(tight, new Vector2(160f, 160f), cramped.First, new Vector2(80, 80));
        check(tightAim == cramped.First, "the roll keeps its original route if tracking would leave no refuge");

        // A simultaneous Silk attack can remove the advertised impact point before the ball lands.
        var current = full;
        var random = new Random(17);
        for (var biteIndex = 0; biteIndex < 4; biteIndex++)
        {
            var pair = DanmakuSlumberingBeetlePlan.PlanCuts(current, box, random);
            var bite = DanmakuBowlbugBiteGeometry.PlanBite(current, [biteIndex], box.X * box.Y, box * 0.5f, random);
            current = bite.Kept;
            var hit = DanmakuSlumberingBeetlePlan.ImpactPoint(current, box, pair.First);
            check(pair.BothSafe && !bite.FullCover && DanmakuVineShamblerChompGeometry.ContainsPoint(current, hit),
                $"rolling cut after bite {biteIndex} preserves a safe side and places the impact inside the updated wall");
        }

        var home = new Vector2(800f, 160f);
        var dock = DanmakuSlumberingBeetlePlan.NearestPerimeterDistance(box, home);
        var dockPoint = DanmakuSlumberingBeetlePlan.PointOnPerimeter(box, dock);
        check(Mathf.Abs(dockPoint.X - (box.X + DanmakuSlumberingBeetlePlan.OutsidePadding)) < 0.6f
            && Mathf.Abs(dockPoint.Y - 160f) < 0.6f,
            "a beetle on the right docks on the outer right edge");
        check(!DanmakuSlumberingBeetlePlan.SegmentEntersBox(box, home, dockPoint), "the approach from the right stays outside the box");
        check(DanmakuSlumberingBeetlePlan.SegmentEntersBox(box, new Vector2(-120f, 160f), dockPoint), "a line through the box is rejected as an approach");

        var perimeter = DanmakuSlumberingBeetlePlan.PerimeterLength(box);
        var clockwise = DanmakuSlumberingBeetlePlan.ChooseClockwise(0f, 1800f, perimeter);
        check(!clockwise && DanmakuSlumberingBeetlePlan.ArcLength(0f, 1800f, clockwise, perimeter) < perimeter * 0.5f,
            "the ride takes the shorter way around the frame");

        var bounds = new Rect2(Vector2.Zero, box);
        var open = DanmakuSlumberingBeetlePlan.PushLeft(new Rect2(180f, 160f, 16f, 16f),
            DanmakuSlumberingBeetlePlan.OpenPush, [], null, bounds);
        check(Mathf.IsEqualApprox(open, 36f), $"an open lane accepts the full 36px nudge (actual {open:F2})");
        Rect2[] wall = [new(0f, 0f, 180f, 336f)];
        var blocked = DanmakuSlumberingBeetlePlan.PushLeft(new Rect2(200f, 160f, 16f, 16f), 40f, wall, null, bounds);
        var stopped = new Rect2(200f - blocked, 160f, 16f, 16f);
        check(blocked < 20f && blocked > 8f && !stopped.Intersects(wall[0], includeBorders: true),
            $"the nudge stops before a hazard (actual {blocked:F2})");
        var already = DanmakuSlumberingBeetlePlan.PushLeft(new Rect2(170f, 160f, 16f, 16f), 26f, wall, null, bounds);
        check(already == 0f, "a soul already inside a hazard is not pushed deeper");
        var edge = DanmakuSlumberingBeetlePlan.PushLeft(new Rect2(10f, 160f, 16f, 16f), 26f, [], null, bounds);
        check(edge <= 10.1f && edge >= 9f, $"the nudge stops at the left wall (actual {edge:F2})");

        Vector2[] shelf = [new(80f, 0f), new(336f, 0f), new(336f, 336f), new(80f, 336f)];
        var pinched = DanmakuSlumberingBeetlePlan.PushLeft(new Rect2(100f, 160f, 16f, 16f), 40f, [], shelf, bounds);
        var pinchedRect = new Rect2(100f - pinched, 160f, 16f, 16f);
        check(pinched < 22f && DanmakuVineShamblerChompGeometry.ContainsPoint(shelf, pinchedRect.GetCenter()),
            $"the nudge stays inside the playable polygon (actual {pinched:F2})");

        var waveBox = new Rect2(Vector2.Zero, box);
        var start = DanmakuSlumberingBeetlePlan.WaveBand(waveBox, fromRight: true, 0f);
        var end = DanmakuSlumberingBeetlePlan.WaveBand(waveBox, fromRight: true, 1f);
        check(end.Position.X < start.Position.X && start.End.X > waveBox.Size.X - 2f && end.Position.X < 2f,
            "the breath travels from the beetle side to the far wall");
        check(DanmakuSlumberingBeetlePlan.WaveFade(0f) == 0f && DanmakuSlumberingBeetlePlan.WaveFade(1f) > 0.95f,
            "the breath fades out over the wave");
    }

    private static bool Outside(Vector2 point, Vector2 box) =>
        point.X < -1f || point.Y < -1f || point.X > box.X + 1f || point.Y > box.Y + 1f;
}
