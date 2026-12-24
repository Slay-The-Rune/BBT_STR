using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using Godot;

internal static class KnowledgeScenarios
{
    internal static void Run(Action<bool, string> check)
    {
        var a = new Rect2(-200, 0, 200, 300);
        var b = new Rect2(160, 0, 200, 300);
        var center = new Rect2(72, 140, 16, 16);
        check(KnowledgeRules.Touch(center, a, b) == null &&
            KnowledgeRules.Touch(new Rect2(0, 72, 16, 16), a, b) == 0 &&
            KnowledgeRules.Touch(new Rect2(144, 72, 16, 16), a, b) == 1,
            "both pages accept first edge contact, no hold or central choice");
        var bursts = Enumerable.Range(0, KnowledgeRules.Bursts);
        check(bursts.Select(i => KnowledgeRules.Damage(17, i)).SequenceEqual(new[] { 6, 6, 5 }) &&
            bursts.Select(i => KnowledgeRules.Damage(18, i)).SequenceEqual(new[] { 6, 6, 6 }),
            "the three volleys partition normal and ascension slap damage");
        check(KnowledgeRules.Lift(0) == 0 && KnowledgeRules.Lift(.19f) == -25 &&
            KnowledgeRules.Lift(.32f) == 111 && KnowledgeRules.Lift(KnowledgeRules.Cycle) == 0,
            "each thrust loads, strikes upward and returns");
        static bool Covered(int wave, float x) => Enumerable.Range(-2, 5).Any(lane =>
            KnowledgeRules.Gap(wave) != lane &&
            Math.Abs(KnowledgeRules.Spacing * lane - x) < KnowledgeRules.WordWidth / 2 + 8);
        check(Enumerable.Range(-148, 297).All(x => bursts.Any(b => Covered(b, x))) &&
            bursts.All(b => !Covered(b, KnowledgeRules.Spacing * KnowledgeRules.Gap(b))),
            "both walls covered, no fixed idle column, the gap is open for a whole volley");
        var pivot = new Vector2(-244, 0);
        check(KnowledgeRules.LockTargets(pivot, [new Vector2(1200, 0), -pivot])
            .SequenceEqual(new[] { pivot, -pivot }), "left attracts first, skip out-of-range targets");
        foreach (int fps in new[] { 30, 60, 120, 144 })
        {
            var hold = new KnowledgeCharge();
            var dt = 1f / fps;
            for (int i = 0; i < fps * 70; i++)
                if (hold.Step(false, dt)) throw new Exception("unattended lesson escaped");
            for (int i = 0; i < fps - 1; i++) hold.Step(true, dt);
            check(!hold.Armed && !hold.Step(false, dt) && hold.Amount == 0,
                $"short hold retries at {fps} fps");
            for (int i = 0; i < fps; i++)
                if (hold.Step(true, dt)) throw new Exception("cut before release");
            check(hold.Armed && hold.Sound && hold.Step(false, dt) && !hold.Step(false, dt),
                $"full yellow hold gives exactly one draw cut at {fps} fps");
            for (int i = 0; i < fps * 2; i++) hold.Step(true, dt);
            hold.Reset();
            check(!hold.Step(false, dt) && !hold.Armed && !hold.Sound,
                "focus loss cancels held input without a cut");
        }
    }
}
