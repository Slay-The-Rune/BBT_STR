using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using Godot;

internal static class KnowledgeScenarios
{
    internal static void Run(DanmakuBulletKey key, Action<bool, string> check)
    {
        var read = new KnowledgeReading();
        for (int i = 0; i < 17; i++) read.Tick(1 / 30f, -1, -1);
        check(!read.Accepted, "a 17 frame skim is not a curse");
        read.Tick(1 / 30f, 1, 1);
        read.Tick(1 / 30f, 0, 0);
        check(!read.Accepted && read.Progress == 0 && read.Last == 1, "return to centre forgets dwell but not last voluntary approach");
        for (int i = 0; i < 18; i++) read.Tick(1 / 30f, 1, 0);
        read.Tick(.5f, -1, -1);
        check(read.Accepted && read.Side == 1 && read.Last == 1, "flood carries no new vote; 18 frames locks one page");
        var mid = new Vector2(168, 168);
        var half = Vector2.One * 8;
        var count = 0;
        var positions = new[] { -160, 0, 160 };
        var cases = from side in new[] { -1, 1 }
                    from x in positions
                    from y in positions
                    from dir in new[] { Vector2.Up, Vector2.Zero, Vector2.Down }
                    from edited in new[] { false, true }
                    select (side, x, y, dir, edited);
        foreach (var (side, x, y, dir, edited) in cases)
        {
            var past = mid + Vector2.Right * side * 13;
            var now = mid + new Vector2(x, y);
            var stamp = KnowledgeStamp.Encode(past, now, dir, mid, edited, true);
            var p = KnowledgeStamp.Decode(stamp, mid * 2, KnowledgeStamp.Edited(stamp));
            if (!KnowledgeStamp.Full(stamp) || p != KnowledgePalms.Lock(mid * 2, past, now, dir, edited))
                throw new Exception("plan changed on wire");
            var first = p.Gap(0);
            if (!p.Touches(0, first + Vector2.Right * 16, half)
                || !p.Touches(1, first, half) || !p.Touches(1, p.Gap(1) + Vector2.Right * 12, half))
                throw new Exception("touching the edge or camping must fail");
            if (p.Touches(2, p.Gap(2), half) || !p.Touches(2, p.Gap(2) + new Vector2(14, 3), half))
                throw new Exception("the far corner, not the centre, decides the last letter");

            foreach (var corner in new Vector2[] { new(-160, -160), new(160, -160), new(160, 160), new(-160, 160) })
            {
                var d = (mid + corner - first).Abs();
                if (Mathf.Max(d.X, d.Y) + (Mathf.Sqrt(2) - 1) * Mathf.Min(d.X, d.Y) >
                    (p.LeadIn(mid * 2) - .5f) * 150) throw new Exception("no time to walk from a far corner");
            }

            // Check display rates too. Record the first centre when the sample
            // crosses the accent, interpolating just as the real player does.
            foreach (int hz in new[] { 30, 60, 75, 120, 144 })
            {
                float frame = 1f / hz;
                var travel = Vector2.Right * (150 * side * KnowledgePalms.Interval);
                var turn = Mathf.Ceil(KnowledgePalms.Interval / frame) * frame;
                var end = first - Vector2.Right * side * 150 * turn;
                if (!edited) end += Vector2.Right * side * 150 * (2 * KnowledgePalms.Interval - turn);
                if (p.Touches(1, first - travel, half) || p.Touches(2, end, half))
                    throw new Exception($"no full slow-move route at {hz}Hz");
            }
            foreach (int speed in new[] { 150, 300 })
            {
                var steps = speed == 300 ? new[] { 3 } : new[] { 5, 6, 7 };
                foreach (var (a, b) in from a in steps from b in steps select (a, b))
                {
                    var second = first - Vector2.Right * (side * a * speed / 30f);
                    var third = edited ? second : second + Vector2.Right * (side * b * speed / 30f);
                    if (p.Touches(0, first, half) || p.Touches(1, second, half) || p.Touches(2, third, half))
                        throw new Exception($"red escape {p} {speed} {a} {b}");
                    count++;
                }
            }
        }
        check(count == 1080, "knowledge forecast and 1080 normal/slow, mirrored and redirected escapes");
        var crystals = Enumerable.Range(0, 8).Select(i =>
            new CyanTarget(key with { Ordinal = (uint)i }, new Vector2(50, 300 - i * 38))).ToList();
        var origin = new Vector2(50, 308);
        var normal = CyanChain.Trace(crystals, crystals[0], Vector2.Up);
        var lesson = CyanChain.Trace(crystals, crystals[0], Vector2.Up, 5);
        var ledger = new CyanLedger(1);
        check(lesson.Length == 5 && normal.Length == 8 &&
              CyanLedger.Verify(crystals, origin, Vector2.Up, normal, 5) == null &&
              CyanLedger.Verify(crystals, origin, Vector2.Up, lesson, 5) != null &&
              ledger.Spend(1) && !ledger.Spend(1) && ledger.Spend(2),
              "one knife per player and a five-target preview/host limit only in the opening");
    }
}
