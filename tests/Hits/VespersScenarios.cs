using Godot;
using BBT_STR.Combat.Patterns;

internal static class VespersScenarios
{
    private static readonly Vector2 Half = new(8, 8);

    internal static void Run(Action<bool, string> check)
    {
        foreach (int fps in new[] { 30, 60, 90, 120 })
        {
            foreach (int shift in new[] { -3, 0, 3 })
            {
                var stage = new KnowledgeVespers();
                int groups = 0;
                for (int i = 0; i <= 15 * fps; i++)
                {
                    float t = i / (float)fps;
                    var point = VespersRoute.Position(t - shift / 30f);
                    int contact = stage.Advance(t, point, Half);
                    if (contact != 0) throw new Exception($"vespers {fps} Hz {shift}f at {t:F3}, {point}, hit {contact:X}");
                    foreach (var bead in stage.Beads)
                        if (bead.Active) groups |= 1 << bead.Group;
                }
                check(groups == (1 << KnowledgeVespers.BeamBase) - 1 && stage.Beads.IsEmpty && stage.Tails.IsEmpty,
                    $"vespers {fps} Hz, offset {shift}, every marked opening reached, clears before grip");
            }
        }

        check(KnowledgeRules.Overload == 22 && KnowledgeRules.DeadlyOverload == 24,
            "overload has one displayed per-hit value at each difficulty");
        CheckOpenings(check);
        CheckSignals(check);
        CheckCadence(check);
        var repeated = new KnowledgeVespers();
        var claimed = new HashSet<int>();
        var keys = new HashSet<int>();
        var idle = new KnowledgeVespers();
        int beams = 0, idleHits = 0;
        var blocked = new bool[41, 41];
        int covered = 0;
        for (int i = 0; i <= 15 * 120; i++)
        {
            float t = i / 120f;
            int mask = idle.Advance(t, Vector2.Zero, Half);
            if ((t < KnowledgeVespers.Guides[0].Fire || t > KnowledgeVespers.Clear) && mask != 0)
                throw new Exception($"vespers warning or return hurt the SOUL at {t:F2}");
            idleHits |= mask;
            var point = KnowledgeVespers.Guides.LastOrDefault(v => v.Crossing <= t).Center;
            repeated.Advance(t, point, Half);
            keys.Clear();
            foreach (var b in repeated.Beads)
                if (!keys.Add(b.Key)) throw new Exception($"duplicate pearl {b.Key} at {t:F3}");
            if (repeated.ClaimContact())
            {
                if (!claimed.Add(repeated.ContactKey) || repeated.ClaimContact())
                    throw new Exception($"duplicate contact at {t:F3}");
                if (repeated.ContactKey >= KnowledgeVespers.BeamBase * KnowledgeVespers.SlotsPerGroup) beams++;
            }
            foreach (var b in idle.Beads)
            {
                if (!b.Active) continue;
                if (t >= KnowledgeVespers.Clear) throw new Exception($"late pearl {b.Key} at {t}");
                int x = Mathf.RoundToInt(b.Center.X / 8);
                int y = Mathf.RoundToInt(b.Center.Y / 8);
                for (int j = Math.Max(-20, x - 2); j <= Math.Min(20, x + 2); j++)
                for (int k = Math.Max(-20, y - 2); k <= Math.Min(20, y + 2); k++)
                    if (!blocked[j + 20, k + 20] && KnowledgeVespers.Touches(new Vector2(8 * j, 8 * k) - b.Center, Half, b.Radius))
                    {
                        blocked[j + 20, k + 20] = true;
                        covered++;
                    }
            }
        }
        check(repeated.ResolvedCount > 7 && beams == KnowledgeVespers.BeamCount,
            "one stable contact per hazard, all seven formerly safe lines turn into beams");
        check((idleHits & (1 << KnowledgeVespers.BeamBase)) != 0 &&
            (idleHits & (7 << KnowledgeVespers.WheelBase)) == 7 << KnowledgeVespers.WheelBase,
            "stationary first opening is safe until its own beam, rings still reach the centre");
        check(covered == blocked.Length, $"even without beams the curtains and wheels cover {covered}/{blocked.Length} stationary samples");
        check(KnowledgeVespers.Touches(new Vector2(15, 0), Half, 7) &&
            !KnowledgeVespers.Touches(new Vector2(14, 14), Half, 7),
            "pearls use a disc against the actual SOUL box, excluding the halo");
    }

    private static void CheckOpenings(Action<bool, string> check)
    {
        for (int i = 0; i < KnowledgeVespers.Choir.Length; i++)
        {
            var wave = KnowledgeVespers.Choir[i];
            var guide = wave.Guide;
            if (wave.At <= guide.Show || wave.Width < 80 || guide.Release <= wave.Crossing)
                throw new Exception($"lead time or clearance of wave {i}");
            var stage = new KnowledgeVespers();
            stage.Advance(wave.Crossing, guide.Center, Half);
            int lips = 0;
            foreach (var bead in stage.Beads)
            {
                if (!bead.Lip || bead.Group != i) continue;
                var side = (KnowledgeVespers.Gate)(bead.Strand / 2);
                var along = KnowledgeVespers.Orient(side, 1, 0);
                if (Math.Abs((bead.Center - guide.Center).Dot(along)) > .01f ||
                    Math.Abs(bead.Center.DistanceTo(guide.Center) - bead.Radius - wave.Width / 2) > .01f)
                    throw new Exception($"opening {i} missed its marker: {bead.Center}");
                lips++;
            }
            if (lips != (wave.From == KnowledgeVespers.Gate.Both ? 4 : 2))
                throw new Exception($"wave {i} missing a marked lip");
        }
        check(true, "all ten curtains, including both crossing pairs, pass through their visible opening");
        for (int i = 0; i < KnowledgeVespers.Guides.Length; i++)
        {
            var v = KnowledgeVespers.Guides[i];
            for (int j = 0; j < 12; j++)
            {
                var p = v.Center + 24 * Vector2.FromAngle(Mathf.Tau * j / 12);
                var stage = new KnowledgeVespers();
                stage.Advance(v.Crossing - .18f, p, Half);
                if (stage.Advance(v.Release, p, Half) != 0)
                    throw new Exception($"guide {i} unsafe at {p}");
            }
            if (!v.Beam) continue;
            if (v.Firing(v.Fire - .001f) || !v.Firing(v.Fire) || !v.Firing(v.Fire + .139f) ||
                v.Firing(v.Fire + .141f) || v.Fire - v.Release < .48f) throw new Exception($"bad seal {i}");
            var delayed = new KnowledgeVespers();
            delayed.Advance(v.Fire - .05f, v.Center, Half);
            int expected = 1 << (KnowledgeVespers.BeamBase + i);
            if ((delayed.Advance(v.Fire + .2f, v.Center, Half) & expected) == 0)
                throw new Exception($"beam {i} lost between frames");
        }
        check(true, "24px positioning tolerance at all eleven circles and at least 480ms to clear each laser");
    }

    private static void CheckSignals(Action<bool, string> check)
    {
        var guides = KnowledgeVespers.Guides;
        var hazard = new KnowledgeVespers();
        for (int i = 0; i <= 15 * 240; i++)
        {
            float t = i / 240f;
            hazard.Advance(t, Vector2.Zero, Half);
            for (int j = 0; j < guides.Length; j++)
            {
                var v = guides[j];
                if (t < KnowledgeVespers.OpenAt(j) || t > v.Release) continue;
                foreach (var bead in hazard.Beads)
                    if (bead.Active && KnowledgeVespers.Touches(bead.Center - v.Center, Half,
                        bead.Radius + KnowledgeVespers.GuideRadius))
                        throw new Exception($"bead {bead.Key} in lit circle {j} at {t:F3}");
                foreach (var beam in guides)
                    if (beam.Firing(t) && Math.Abs((beam.Center - v.Center)[beam.Horizontal ? 1 : 0]) <
                        8 + KnowledgeVespers.GuideRadius + KnowledgeVespers.RayHalfWidth)
                        throw new Exception($"live beam in lit circle {j} at {t:F3}");
            }
        }
        check(true, "all positions inside a complete 29px circle clear every previous hazard at 240 Hz");

        // React to the visible signal. Do not start the next leg from a
        // memorized timeline or anticipate which way the next exit will be.
        foreach (int rate in new[] { 30, 60, 90, 120 })
        foreach (bool waitForRing in new[] { false, true })
        foreach (float lag in new[] { .05f, .15f, .25f, .30f })
        {
            var field = new KnowledgeVespers();
            Vector2 heart = Vector2.Zero;
            int current = 0;
            for (int i = 0; i < 15 * rate; i++)
            {
                float t = i / (float)rate;
                if (current + 1 < guides.Length)
                {
                    float visible = guides[current + 1].Show;
                    if (waitForRing)
                        visible = Math.Max(visible + KnowledgeVespers.FadeIn,
                            KnowledgeVespers.OpenAt(current + 1) + KnowledgeVespers.FillTime);
                    int shown = Mathf.CeilToInt(Math.Max(visible, guides[current].Release) * rate);
                    if (i >= shown + Mathf.CeilToInt(lag * rate) + 1) current++;
                }
                var v = guides[current].Center - heart;
                var d = v.Abs();
                if (Math.Max(d.X, d.Y) >= 3.5f)
                {
                    var dir = new Vector2(d.X * 2.4f < d.Y ? 0 : Mathf.Sign(v.X),
                        d.Y * 2.4f < d.X ? 0 : Mathf.Sign(v.Y));
                    heart += dir.Normalized() * 300 / rate;
                }
                if (field.Advance(t, heart, Half) != 0)
                    throw new Exception($"reacting to signal {current} at {rate}Hz, {lag}s, closed={waitForRing}, t={t:F3}");
            }
        }
        check(true, "normal eight-way movement follows new signals with up to 300ms reaction time, including late circle clearance");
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
