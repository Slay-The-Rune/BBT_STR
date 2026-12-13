using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using Godot;

internal static class BowlbugBiteScenarios
{
    internal static void Run(Action<bool, string> check)
    {
        var heart = new Vector2(168, 168);
        var dash = new Vector2(420, 168);
        var end = new Vector2(0, 168);
        var card = heart + new Vector2(65, 0);
        var shieldHit = DanmakuBowlbugCharge.Contact(dash, end, card, card, DanmakuBowlbugCharge.CardRadius);
        var bodyHit = DanmakuBowlbugCharge.Contact(dash, end, heart, heart, 8);
        check(shieldHit > 0 && shieldHit < bodyHit, "a satellite can intercept before the heart even in one long frame");
        check(DanmakuBowlbugCharge.Contact(dash, end, heart + Vector2.Up * 52, heart + Vector2.Up * 52, 8) < 0,
            "clearing the dash leaves the rock free to hit the wall");
        check(DanmakuBowlbugCharge.Contact(dash, end, heart + Vector2.Up * 52, heart + Vector2.Down * 52, 8) > 0,
            "relative sweep catches a crossing heart");
        var one = DanmakuBowlbugCharge.Orbit(heart, 0, 2, 0.6f);
        var two = DanmakuBowlbugCharge.Orbit(heart, 1, 2, 0.6f);
        check(one.Lerp(two, 0.5f).DistanceTo(heart) < 0.01f, "two cards stay opposite each other around their owner");
        var a = DanmakuBowlbugCharge.Throw(Vector2.Zero, 0.3f);
        var b = DanmakuBowlbugCharge.Throw(Vector2.Zero, 0.6f);
        check(a.X < 0 && a.Y > 0 && (a.X * 2 == b.X) && (a.Y * 4 == b.Y),
            "the broken-wall exit follows a horizontal projectile under gravity");
        var shift = DanmakuBowlbugCharge.FrameShift(0.5f);
        var angle = DanmakuBowlbugCharge.FrameAngle(0.5f);
        check(shift.X < 0 && shift.Y > 0 && angle < 0 &&
              DanmakuBowlbugCharge.FrameShift(1f).Y == 4 * shift.Y && DanmakuBowlbugCharge.FrameAngle(1f) == angle * 2,
            "the broken arena spins at a steady rate as it accelerates down and left");
        check(DanmakuBowlbugCharge.LeftWall([new(0, 0), new(100, 0), new(100, 100), new(0, 100), new(25, 50)], 50) == 25,
            "the finishing blow meets a pre-existing bite on the actual left edge");

        Vector2[] poly =
        [
            new(0f, 0f),
            new(336f, 0f),
            new(336f, 336f),
            new(0f, 336f),
        ];
        var initialArea = DanmakuBowlbugBiteGeometry.PolygonArea(poly);
        var random = new Random(123456);

        // 前 3 口（单回合）：每口约 4.5% 初始面积（允许合理容差 3% ~ 6.5%），四边均可正常啃咬。
        var turn1Removed = 0f;
        for (var i = 0; i < 3; i++)
        {
            var soul = new Vector2(60f + i * 100f, 90f + i * 70f);
            var sides = DanmakuBowlbugBiteGeometry.OrderSidesToward(poly, soul, busySides: null, lastSide: null, random);
            var plan = DanmakuBowlbugBiteGeometry.PlanBite(poly, sides, initialArea, soul, random);
            check(!plan.FullCover, $"turn 1 bite {i + 1} cuts a real notch");
            var before = DanmakuBowlbugBiteGeometry.PolygonArea(poly);
            var after = DanmakuBowlbugBiteGeometry.PolygonArea(plan.Kept);
            var removed = before - after;
            var frac = removed / initialArea;
            check(frac >= 0.028f && frac <= 0.068f, $"turn 1 bite {i + 1} removes ~4.5% initial area (actual {frac:P2})");
            check(DanmakuBowlbugBiteGeometry.FitsSquare(plan.Kept, DanmakuBowlbugBiteGeometry.MinRemnantSidePx),
                $"turn 1 bite {i + 1} preserves at least a 56x56 remnant");
            turn1Removed += removed;
            poly = plan.Kept;
        }
        check(turn1Removed / initialArea >= 0.10f && turn1Removed / initialArea <= 0.18f,
            $"single bug 3 bites remove ~13.5% initial area (actual {turn1Removed / initialArea:P2})");

        // 连续多回合啃咬直到缩至 56x56 保底残块，确认永不退化且触发 FullCover 软狂暴。
        var sawFullCover = false;
        int? lastSide = null;
        for (var step = 0; step < 32; step++)
        {
            var target = DanmakuVineShamblerChompGeometry.SafeInteriorPoint(poly, new Vector2(168f, 168f));
            var sides = DanmakuBowlbugBiteGeometry.OrderSidesToward(poly, target, busySides: null, lastSide: lastSide, random);
            var plan = DanmakuBowlbugBiteGeometry.PlanBite(poly, sides, initialArea, target, random);
            if (plan.FullCover)
            {
                sawFullCover = true;
                check(plan.Kept.Length == poly.Length && plan.Chunk.Length == poly.Length,
                    "full-cover soft enrage preserves polygon without shrinking further");
                break;
            }

            check(plan.Kept.Length >= 4 && DanmakuBowlbugBiteGeometry.FitsSquare(plan.Kept, DanmakuBowlbugBiteGeometry.MinRemnantSidePx),
                $"bite step {step} keeps a valid >=56x56 polygon");
            poly = plan.Kept;
            lastSide = sides[0];
        }
        check(sawFullCover, "repeated bites reach the 56x56 remnant full-cover soft enrage cleanly");

        // 验证泛化四向斜向呕吐：从四条边各自吐出，落点均落在对面远端带内。
        Vector2[] rect =
        [
            new(0f, 0f),
            new(336f, 0f),
            new(336f, 336f),
            new(0f, 336f),
        ];
        foreach (var axis in DanmakuBowlbugBiteGeometry.CardinalAxes)
        {
            var anchor = DanmakuBowlbugBiteGeometry.FindOuterAnchor(rect, axis, 168f);
            var ok = DanmakuBowlbugBiteGeometry.TryPlanSpit(rect, axis, anchor, slantSign: 1f, out var spawn, out var impact, out var inward);
            var away = -axis;
            check(ok && !DanmakuVineShamblerChompGeometry.ContainsPoint(rect, spawn),
                $"generalized spit from {axis} spawns outside the polygon");
            check(impact.Dot(away) > anchor.Dot(away) + 200f,
                $"generalized spit from {axis} impacts the far opposite edge");
            check(inward.Dot(axis) > 0.5f,
                $"generalized spit from {axis} computes inward normal back into the box");
        }
    }
}
