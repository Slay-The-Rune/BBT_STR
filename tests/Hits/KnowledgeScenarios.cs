using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using Godot;

internal static class KnowledgeScenarios
{
    internal static void Run(Action<bool, string> check)
    {
        VespersScenarios.Run(check);
        var paper = new Vector2(240, 338);
        var bounds = new Rect2(Vector2.Zero, KnowledgeRules.GiftFrame - new Vector2(24, 24));
        var origin = bounds.GetCenter();
        var left = new Rect2(origin - new Vector2(KnowledgeRules.PageOffset, 18) - paper / 2, paper);
        var right = new Rect2(left.Position + Vector2.Right * KnowledgeRules.PageOffset * 2, paper);
        var soulSize = new Vector2(16, 16);
        check(bounds.Encloses(left.Grow(9)) && bounds.Encloses(right.Grow(9)) &&
            KnowledgeRules.Touch(new Rect2(origin - soulSize / 2, soulSize), left, right) == null &&
            KnowledgeRules.Touch(new Rect2(left.End.X, origin.Y, 16, 16), left, right) == 0 &&
            KnowledgeRules.Touch(new Rect2(right.Position.X - 16, origin.Y, 16, 16), left, right) == 1,
            "both cards fit inside the rim and accept one edge contact");

        var first = KnowledgeRules.RevealLine(0);
        var last = KnowledgeRules.RevealLine(1);
        check(first < left.Position.Y - origin.Y && last >= left.End.Y - origin.Y &&
            Enumerable.Range(1, 60).All(i => KnowledgeRules.RevealLine(i / 60f) >
                KnowledgeRules.RevealLine((i - 1) / 60f)),
            "the presenting wrists traverse both card faces from top to bottom");

        var bursts = Enumerable.Range(0, KnowledgeRules.Bursts);
        check(bursts.Select(i => KnowledgeRules.Damage(17, i)).SequenceEqual(new[] { 3, 3, 3, 4, 4 }) &&
            bursts.Select(i => KnowledgeRules.Damage(18, i)).SequenceEqual(new[] { 3, 3, 4, 4, 4 }),
            "the five volleys partition normal and ascension slap damage");
        check(KnowledgeRules.Lift(0, 318) == 0 && KnowledgeRules.Lift(.145f, 318) == -31 &&
            KnowledgeRules.Lift(KnowledgeRules.Contact, 318) == 318 && KnowledgeRules.Lift(KnowledgeRules.Cycle, 318) == 0 &&
            Math.Abs(Mathf.RadToDeg(KnowledgeRules.WrapAngle) - 42) < .001f,
            "thrust reaches the measured bar and returns, second arm is 42 degrees away");

        check(bursts.Select(KnowledgeRules.Vent).Distinct().Count() == 5 && KnowledgeRules.Cycle < 1.6f &&
            KnowledgeRules.EmitTime(4, 5) < KnowledgeRules.Cycle, "five sites and enough time to emit the whole fan");

        DanmakuTensionPoints.Reset();
        DanmakuTensionPoints.AddPercent(60, 20);
        DanmakuTensionPoints.AddPercent(95, 21);
        check(DanmakuTensionPoints.ApplyMindRot(20) && !DanmakuTensionPoints.ApplyMindRot(20) &&
            DanmakuTensionPoints.DisplayPercent == 60 && DanmakuTensionPoints.Capacity(20) == 85 &&
            DanmakuTensionPoints.Capacity(21) == 100 && DanmakuTensionPoints.GetDisplayPercent(21) == 95,
            "Mind Rot leaves a partial meter and the other player untouched");
        DanmakuTensionPoints.ApplyMindRot(21);
        DanmakuTensionPoints.AddPercent(90, 20);
        check(DanmakuTensionPoints.DisplayPercent == 85 && DanmakuTensionPoints.GetDisplayPercent(21) == 85 &&
            DanmakuTensionPoints.IsFull && Math.Abs(DanmakuTensionPoints.FillFraction - .85f) < .0001f,
            "Mind Rot clips only the excess and blocks gains past 85 percent");
        DanmakuTensionPoints.RemovePercent(27);
        check(DanmakuTensionPoints.DisplayPercent == 58, "TP costs keep their original units");
        DanmakuTensionPoints.Reset();
        DanmakuTensionPoints.ApplyMindRot(20);
        DanmakuTensionPoints.Reset();
        check(DanmakuTensionPoints.Capacity(20) == 100 && DanmakuTensionPoints.Capacity(21) == 100,
            "leaving the fight restores capacity even when the broken meter was empty");

        foreach (var wave in bursts)
        {
            var delta = new Vector2(new[] { 23, 83, -47, -11, 53 }[wave], 375);
            int rays = 0;
            for (int j = 0; j < KnowledgeRules.Rows; j++)
                for (int k = 0; k < KnowledgeRules.Rays; k++)
                {
                    var v = KnowledgeRules.Ray(delta, wave, j, k);
                    if (v.Y >= 0 || Math.Abs(v.X) < .001f) throw new Exception("non-diagonal word");
                    var cross = v.X * delta.Y / -v.Y - delta.X;
                    if (Math.Abs(cross - KnowledgeRules.Pitch * KnowledgeRules.Gap(wave)) <= KnowledgeRules.WordWidth / 2 + 8)
                        throw new Exception("a ray closed the intended opening");
                    rays++;
                }
            check(rays == 30, "thirty outward word rays per neural discharge");
        }

        var size = Vector2.One * 336;
        var landings = 0;
        for (int x = 20; x <= 316; x += 8)
            for (int y = 20; y <= 316; y += 8)
            {
                var p = new Vector2(x, y);
                var box = new Rect2(p - soulSize / 2, soulSize);
                var high = KnowledgeRules.Crushed(box, size.Y, 0);
                var low = KnowledgeRules.Crushed(box, size.Y, 1);
                if (high && low) throw new Exception("overlapping pressure bands");
                if (high || low)
                {
                    var dest = KnowledgeRules.Eject(p, size, high ? 0 : 1);
                    var after = new Rect2(dest - soulSize / 2, soulSize);
                    if (KnowledgeRules.Crushed(after, size.Y, 0) || KnowledgeRules.Crushed(after, size.Y, 1))
                        throw new Exception("knockback forced a second hit");
                    landings++;
                }
                var mark = KnowledgeRules.Palm(p, size);
                if (mark.DistanceTo(p) > CyanChain.Reach) throw new Exception("palm outside range");
            }
        check(landings > 950 && Math.Abs(2 * KnowledgeRules.HalfBeat - 60f / 132) < .00001f,
            "top and bottom ejections have a safe landing, third contact follows two half-beats");

        var blade = new CyanBlade();
        var pos = size / 2;
        var palm = new CyanTarget(default, KnowledgeRules.Palm(pos, size));
        var marks = new List<CyanTarget> { palm };
        blade.Track(marks, pos, true);
        check(blade.Target == palm, "normal cyan lock attaches to the palm");
        blade.Step(marks, pos, true, true, false, Vector2.Left);
        check(blade.Aiming && blade.Direction == Vector2.Left &&
            blade.Step(marks, pos, true, true, true, Vector2.Zero) == null && !blade.Aiming,
            "the slow key cancels an aimed palm slash");
        blade.Step(marks, pos, true, false, false, Vector2.Zero);
        blade.Step(marks, pos, true, true, false, Vector2.Up);
        var path = blade.Step(marks, pos, true, false, false, Vector2.Zero);
        check(path is [{ Target: var one }] && one == palm &&
            blade.Step(marks, pos, true, false, false, Vector2.Zero) == null,
            "one press and release slashes exactly one palm without a charge gate");
    }
}
