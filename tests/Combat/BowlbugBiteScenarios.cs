using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using Godot;

internal static class BowlbugBiteScenarios
{
    internal static void Run(Action<bool, string> check)
    {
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
