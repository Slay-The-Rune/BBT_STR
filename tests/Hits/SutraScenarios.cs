using BBT_STR.Combat.Patterns;
using Godot;

internal static class SutraScenarios
{
    private static readonly Vector2 Half = new(8, 8);

    internal static void Run(Action<bool, string> check)
    {
        check(KnowledgeRules.Overload == 22 && KnowledgeRules.DeadlyOverload == 24,
            "overload has one displayed per-hit value at each difficulty");
        CheckPage(check);
        CheckBrush(check);
        CheckBurst(check);
        CheckSteering(check);
        CheckClearance(check);
        CheckCadence(check);
    }

    private static void CheckPage(Action<bool, string> check)
    {
        foreach (int fps in new[] { 30, 60, 90, 120 })
        foreach (float shift in new[] { -.05f, 0, .05f })
        {
            var page = new KnowledgeSutra();
            ulong sockets = 0;
            for (int i = 0; i <= 20 * fps; i++)
            {
                float t = i / (float)fps;
                var point = SutraRoute.Position(t - shift);
                var contact = page.Advance(t, point, Half);
                if (contact != 0) throw new Exception($"sutra {fps} Hz {shift}s at {t:F3}, {point}, hit {contact:X}");
                foreach (var mark in page.Letters)
                {
                    if (!mark.Pulled) continue;
                    if (!mark.Splinter) sockets |= 1UL << mark.Id;
                    if (mark.Active && (t >= KnowledgeSutra.Clear || mark.Erased >= 0))
                        throw new Exception($"late letter {mark.Id} at {t}");
                    if (mark.Active && !mark.Nib && mark.Position != KnowledgeSutra.Ripple(mark, page.Time))
                        throw new Exception($"letter {mark.Id} left its own ink");
                }
                if (page.Released != sockets) throw new Exception($"stale ring at {t}");
            }
            check(sockets == (1UL << 55) - 1 && page.Drawn == 55 && page.Erased > 0 &&
                page.Fragments == 16 && page.Letters.Where(x => x.Splinter).All(x => x.Ignited) &&
                page.Letters.Count(x => x.Erased >= 0) == page.Erased,
                $"sutra {fps} Hz, offset {shift}s, all 55 letters leave their seats and the brush erases ink");
        }

        var reading = new KnowledgeSutra();
        check(reading.Advance(KnowledgeSutra.First - .02f, Vector2.Zero, Half) == 0 &&
            reading.Released == 0 && reading.Letters.All(x => !x.Pulled && !x.Active),
            "the pull and the inside-out opening release no flying signs");
        for (int round = 0; round < 6; round++)
        {
            float t = KnowledgeSutra.StartOf(round);
            var here = new Vector2(26 * round - 80, 120 - 40 * round);
            reading.Advance(t, here, Half);
            var pen = reading.Pens[round];
            check(pen.Pulled && reading.Drawn == 9 * round + 1 && pen.Position == pen.Home &&
                reading.Spot(round).DistanceTo(here) < .001f, $"wave {round} leaves one socket and remembers its reader");
            reading.Advance(t + .5f, here + Vector2.Right * 90, Half);
            var group = reading.Letters.Where(x => x.Round == round).ToArray();
            check(group.Length == (round == 5 ? 10 : 9) && group.Count(x => x.Nib) == 1 &&
                group.All(x => x.Pulled && !x.Active && x.Position.DistanceTo(here) < .001f),
                $"wave {round} arrives together at the original position without hurting the reader");
        }
        check(!reading.Letters[0].Nib && reading.Letters[0].Round == 5 && reading.Drawn == 55,
            "the top letter joins the sixth group and never drops by itself");
    }

    private static void CheckBurst(Action<bool, string> check)
    {
        foreach (var corner in new[] { Vector2.Zero, new Vector2(157, 157), new Vector2(-158, 158) })
        {
            var page = new KnowledgeSutra();
            page.Advance(KnowledgeSutra.Hold, corner, Half);
            var fixedPoint = page.BurstPoint;
            var away = corner.Lerp(new Vector2(99, -48), .25f);
            var last = page.Pens[^1];
            if (page.Advance(KnowledgeSutra.Burst - .02f, away, Half) != 0 ||
                fixedPoint != corner || fixedPoint != last.Position || page.Fragments != 0 || last.Active)
                throw new Exception("the charging brush did not stay at its last ink point");
            check(page.Advance(KnowledgeSutra.Burst + .05f, fixedPoint, Half) == 0 &&
                page.Fragments == 16 && page.Letters.Where(x => x.Splinter).All(x => x.Pulled &&
                x.Origin == fixedPoint && !x.Active && x.Position.DistanceTo(fixedPoint) > 1),
                $"the sixteen traces fan out safely from {fixedPoint}");
            page.Advance(KnowledgeSutra.Clear, away, Half);
            check(page.Letters.All(x => !x.Active) && KnowledgeSutra.End - KnowledgeSutra.Clear >= .8f,
                "the last burst clears before the handoff to the two squeezes");
        }

        // A contact above bit 63 must never consume the key for an earlier slot.
        var centre = new KnowledgeSutra();
        var splinter = centre.Letters[^1];
        centre.Advance(KnowledgeSutra.Burst + .8f, Vector2.Zero, Half);
        float at = KnowledgeSutra.Burst + .82f;
        var target = KnowledgeSutra.Ripple(splinter, at);
        UInt128 mask = centre.Advance(at, target, Half);
        check((mask & (UInt128.One << splinter.Id)) != 0 && centre.ContactKey == splinter.Id &&
            centre.ClaimContact() && !centre.ClaimContact() && !centre.Letters[splinter.Id - 64].Spent,
            "the sixteenth splinter carries its own per-hit identity");
    }

    // Exercise the same eight-way input as the audition and the two live clients.
    private static void CheckSteering(Action<bool, string> check)
    {
        foreach (int hz in new[] { 30, 60, 90, 120 })
        foreach (bool late in new[] { false, true })
        foreach (bool queued in new[] { false, true })
        {
            var page = new KnowledgeSutra();
            var position = Vector2.Zero;
            var previous = Vector2.Zero;
            for (int i = 0; i < SutraRoute.Clear * hz; i++)
            {
                float t = i / (float)hz;
                page.Advance(t, position, Half);
                if (page.ClaimContact() && (!late || page.ContactKey != page.Pens[0].Id))
                    throw new Exception($"unexpected hit at {t:F3}, {hz} Hz, late={late}");
                var direction = Vector2.Zero;
                foreach (var key in SutraRoute.Steer(t, position, late))
                    direction += key switch
                    {
                        Key.Left => Vector2.Left, Key.Right => Vector2.Right,
                        Key.Up => Vector2.Up, Key.Down => Vector2.Down,
                        _ => throw new Exception("unexpected direction")
                    };
                float step = queued ? ((i + 1) * 1000 / hz - i * 1000 / hz) * .3f : 300f / hz;
                position += (queued ? previous : direction).Normalized() * step;
                previous = direction;
            }
            check(page.ResolvedCount == (late ? 1 : 0), $"eight-way reader at {hz} Hz, delayed start={late}, queued={queued}");
        }
    }

    private static void CheckBrush(Action<bool, string> check)
    {
        var trace = new KnowledgeSutra();
        var claimed = new HashSet<int>();
        for (int i = 0; i <= 20 * 120; i++)
        {
            float t = i / 120f;
            trace.Advance(t, new Vector2(10 * t - 72, 0), Half);
            foreach (var nib in trace.Pens)
            {
                if (!nib.Active) continue;
                if (Math.Abs(nib.Position.X - (10 * (t - .52f) - 72)) > .001f)
                    throw new Exception($"pen {nib.Id} lost the delayed path at {t}");
            }
            if (!trace.ClaimContact()) continue;
            if (t < KnowledgeSutra.First + .52f || t >= KnowledgeSutra.Clear || !claimed.Add(trace.ContactKey) || trace.ClaimContact())
                throw new Exception($"early, late or duplicate hit at {t:F3}");
        }
        check(trace.ResolvedCount == 6 && trace.Pens.All(x => x.Spent && !x.Active),
            "six pens follow the reader with 520 ms lag, each resolves once");

        var page = new KnowledgeSutra();
        page.Advance(0, Vector2.Zero, Half);
        var first = page.Pens[0];
        check(page.Advance(KnowledgeSutra.First + .519f, Vector2.Zero, Half) == 0 &&
            page.Advance(KnowledgeSutra.First + .75f, Vector2.Zero, Half) == (1UL << first.Id) &&
            page.Advance(KnowledgeSutra.First + .75f, Vector2.Zero, Half) == 0 && page.Advance(.2f, Vector2.Zero, Half) == 0,
            "missing a render frame cannot skip the brush or repeat it during a pause");
        check(KnowledgeSutra.Touches(new Vector2(17, 0), Half, 9) &&
            !KnowledgeSutra.Touches(new Vector2(15, 15), Half, 9),
            "only the solid ink touches the actual SOUL box");
    }

    private static void CheckClearance(Action<bool, string> check)
    {
        int held = 0, lit = 0, erased = 0;
        foreach (float radius in new[] { 32, 54, 80, 115, 145 })
        foreach (float speed in new[] { -265, -185, -100, 77, 146, 215 })
        {
            var page = new KnowledgeSutra();
            UInt128 ignition = 0, winding = 0, gone = 0;
            for (int i = 0; i <= 20 * 120; i++)
            {
                float t = i / 120f;
                Vector2 heart = Vector2.FromAngle(t * speed / radius) * radius;
                page.Advance(t, heart, Half);
                foreach (var s in page.Letters)
                {
                    if (s.Nib || !s.Pulled) continue;
                    UInt128 bit = UInt128.One << s.Id;
                    if (s.Erased >= 0 && (gone & bit) == 0)
                    {
                        if (s.Active || !page.Pens.Any(p => p.Pulled && p.Position.DistanceTo(s.Position) < 23))
                            throw new Exception($"erasure without the brush at {t:F3}");
                        gone |= bit;
                        erased++;
                    }
                    if (s.Arming >= 0) winding |= bit;
                    else if ((winding & bit) != 0) { winding &= ~bit; held++; }
                    if (!s.Ignited || (ignition & bit) != 0) continue;
                    if (s.Arming < 0 || page.Time - s.Arming < .1999f ||
                        KnowledgeSutra.Touches(s.Position - heart, Half, 24.5f))
                        throw new Exception($"letter {s.Id} first went live on the player at {t:F3}");
                    ignition |= bit;
                    lit++;
                }
            }
        }
        check(held > 0 && lit > 800 && erased > 0,
            $"closing in delays individual letters ({held} held, {lit} armed, {erased} erased) without cancelling a wave");
    }

    private static void CheckCadence(Action<bool, string> check)
    {
        const float beat = 2 * KnowledgeRules.HalfBeat;
        float worst = 0;
        foreach (var fps in new[] { 30, 60, 90, 120 })
        for (int delay = 0; delay < 451; delay += 15)
        {
            float start = 32 + delay * .001f;
            var clock = new KnowledgeCadence(Mathf.RoundToInt(start * 1000));
            float branch = float.PositiveInfinity;
            int armed = 0, hit = 0;
            for (int frame = 1; frame <= 3 * fps; frame++)
            {
                float now = start + frame / (float)fps;
                float mix = MathF.Floor(now * 48000 / 1024) * 1024 / 48000f;
                int ms = Mathf.RoundToInt((mix >= branch ? mix + 381 * beat : mix) * 1000);
                float previous = clock.Time;
                if (clock.Step(1f / fps, ms))
                {
                    branch = MathF.Ceiling((now + .24f) / beat) * beat;
                    armed++;
                }
                if (clock.Time < previous || !clock.Listening) throw new Exception("tempo went backwards or lost the mixer");
                if (hit < 3 && clock.Time >= (hit == 2 ? KnowledgeCadence.Grip : hit * KnowledgeRules.HalfBeat))
                {
                    worst = Math.Max(worst, Math.Abs(now - branch - KnowledgeCadence.Attack - hit * KnowledgeRules.HalfBeat));
                    hit++;
                }
            }
            if (armed != 1 || hit != 3 || !clock.Joined) throw new Exception("missing phase transition");
        }
        check(worst <= .045f, $"all three contacts stay on the transition, worst simulated error {worst * 1000:F1} ms");
        foreach (int initial in new[] { 0, -1, 44200 })
        {
            var clock = new KnowledgeCadence(initial);
            int requests = 0;
            for (int i = 0; i < 160; i++)
                if (clock.Step(1 / 60f, initial)) requests++;
            check(!clock.Listening && clock.Time > .46f && requests == 1, "stalled or missing music falls back without stalling the lesson");
        }
        var tiny = new KnowledgeCadence(0);
        int changes = 0;
        for (int i = 0; i < 4000; i++)
            if (tiny.Step(.0005f, 0)) changes++;
        check(tiny.Time > .55f && changes == 1, "sub-millisecond updates cannot stick to a rounded strike");

        check(KnowledgeCadence.Squeeze(0) == 1 && KnowledgeCadence.Squeeze(-.12f) == 0 &&
            KnowledgeCadence.Squeeze(.16f) == 0 && KnowledgeCadence.MusicGain(.12f) == 1 &&
            Math.Abs(KnowledgeCadence.MusicGain(.32f) - .52f) < .001f, "full closure on contact, music duck follows the third attack");
    }
}
