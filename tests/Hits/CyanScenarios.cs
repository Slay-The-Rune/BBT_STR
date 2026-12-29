using Godot;
using BBT_STR.Combat;

internal static class CyanScenarios
{
    internal static void Run(DanmakuBulletKey key, Action<bool, string> check)
    {
        CheckSoundCues(check);
        var soul = new Vector2(150, 240);
        CyanTarget Dot(uint id, float x, float y) => new(key with { Ordinal = id }, new(x, y));
        List<CyanTarget> field = [
            Dot(0,150,196), Dot(1,150,124), Dot(2,91,96), Dot(3,211,94), Dot(4,31,128),
            Dot(5,64,35), Dot(6,236,33), Dot(7,287,107), Dot(8,234,196), Dot(9,267,257),
            Dot(10,194,291), Dot(11,46,232), Dot(12,50,303)
        ];
        var start = CyanChain.Pick(field, soul)!.Value;
        List<CyanTarget> Sample(float f) => Enumerable.Range(0, CyanPracticeLayout.Count)
            .Select(i => new CyanTarget(key with { Ordinal = (uint)i }, CyanFixture.Fork(i,f))).ToList();
        check(Sample(46).SequenceEqual(field) && CyanPracticeLayout.Arrival == soul,
            "practice fork matches the reference coordinates exactly");
        for (var f = 0; f < 60; f++)
        {
            var choice = Sample(f);
            var dot = CyanChain.Pick(choice,soul)!.Value;
            if (CyanChain.Trace(choice.GetRange(0,4),dot,Vector2.Up).Length != 4 ||
                CyanChain.Trace(choice,dot,Vector2.Up).Length != 8 ||
                CyanChain.Trace(choice,dot,Vector2.Right).Length != 4) throw new Exception("Lost the fork at " + f);
        }
        var up = CyanChain.Trace(field, start, Vector2.Up);
        var right = CyanChain.Trace(field, start, Vector2.Right);
        static bool Order(CyanLink[] path, params uint[] expected) =>
            path.Select(x => x.Target.Key.Ordinal).SequenceEqual(expected);
        check(Order(up, 0,1,2,3,5,6,4,7) && up.Select(l => l.Parent).SequenceEqual([0,0,1,1,2,3,2,3]),
            "cyan up: breadth-first eight, one branch per parent before second branches");
        check(Order(right, 0,8,9,10) && right[^1].Level == 3, "cyan right: four turning around a corner");
        check(Order(CyanChain.Trace(field, start, Vector2.Down), 0), "empty 45 degree sector cuts only starter");
        check(CyanChain.Pick([Dot(1, 0, 60)], default) != null &&
              CyanChain.Pick([Dot(2, 0, 60.01f)], default) == null, "closed 60 px selection radius");
        var zero = Dot(0,0,0);
        var line = new List<CyanTarget>{ zero, Dot(1,130,0), Dot(2,220,0), Dot(3,310.01f,0) };
        check(Order(CyanChain.Trace(line, zero, Vector2.Right), 0,1,2), "opening bridges space, then 90 px inclusive");
        check(Order(CyanChain.Trace([zero,Dot(1,100,41),Dot(2,80,34)], zero, Vector2.Right),0,1,2),
            "sector extends 22.5 degrees on each side");
        List<CyanTarget> loop = [zero,Dot(1,140,0),Dot(3,140,50),Dot(2,140,-50),Dot(4,190,0),
            Dot(5,220,50),Dot(6,220,-50),Dot(7,270,0),Dot(8,300,0),Dot(9,320,0)];
        var full = CyanChain.Trace(loop, zero, Vector2.Right);
        loop.Reverse();
        check(full.Length == 10 && full.Select(x => x.Target.Key).Distinct().Count() == 10
            && full[2].Target.Key.Ordinal == 2 && full[4].Target.Key.Ordinal == 4 && full[4].Parent == 2
            && CyanChain.Matches(full, CyanChain.Trace(loop, zero, Vector2.Right)),
            "stable exact ties, shared child claimed once, closed loops beyond eight");
        var longLine = Enumerable.Range(0, 24).Select(i => Dot((uint)i, i * 85, 0)).ToList();
        var twenty = CyanChain.Trace(longLine,zero,Vector2.Right);
        check(twenty.Length == 20 && twenty[^1].Parent == 18 && twenty[^1].Level == 19
            && twenty.Select(h => h.Target.Key).Distinct().Count() == 20
            && CyanLedger.Verify(longLine,default,Vector2.Right,twenty) != null,
            "twenty unique hits, stops before 21, deep parent indices survive verification");
        var rings = Enumerable.Range(0,21)
            .Select(i => new CyanTarget(key with {Ordinal=(uint)i}, CyanFixture.Rings(i,46))).ToList();
        var at = new Vector2(170,135);
        var burst = CyanChain.Trace(rings,CyanChain.Pick(rings,at)!.Value,Vector2.Up);
        check(burst.Length == 20 && CyanLedger.Verify(rings,at,Vector2.Up,burst) != null,
            "reinforced rings can actually reach twenty from inside the arena");
        var counter = new CyanCounter();
        counter.Tick(0,20);
        check(counter.Value==20 && counter.Rainbow && counter.IsPreview, "instant 20-hit preview");
        counter.Tick(0,4);
        check(!counter.Rainbow && counter.Value==4, "turning away removes rainbow");
        foreach (var route in new[] {twenty,burst})
        {
            counter.Confirm(route);
            var seen = new List<int>();
            for (var i=0;i<120;i++)
            {
                if (counter.Value>0 && !seen.Contains(counter.Value)) seen.Add(counter.Value);
                if ((counter.Value>=12)!=counter.Rainbow) throw new Exception("Wrong spectrum threshold");
                if (counter.Value>0 && (counter.Value==12 || counter.Value==20) &&
                    counter.SinceHit==0 && (counter.SinceRainbow==0)!=(counter.Value==12))
                    throw new Exception("Rainbow should explode exactly once");
                counter.Tick(1/60f,0);
            }
            check(seen.SequenceEqual(Enumerable.Range(1,20)), "individual accents and rainbow at twelve");
        }
        foreach (var size in new[] {new Vector2(1920,1080),new(1280,720),new(2560,1080),new(1024,768)})
        {
            var watch = CyanPendulum.Fit(size);
            var left = watch.Center(0);
            var farSide = watch.Center(1);
            check(left.X-watch.Radius<=0 && farSide.X+watch.Radius>=size.X &&
                watch.Radius*2>=size.Y/2 && left.IsEqualApprox(watch.Center(2)) &&
                Mathf.Abs(watch.Center(0.5f).X-size.X/2)<0.01f &&
                Enumerable.Range(0,240).All(i=>Mathf.Abs(watch.Center(i/120f).DistanceTo(watch.Pivot)-watch.Length)<0.01f),
                $"two-second edge-to-edge pocket watch at {size.X} x {size.Y}");
            var energy = watch.Gravity * watch.Length * (1-Mathf.Cos(watch.Arc));
            for (var i=1;i<240;i++)
            {
                var time = i/120f;
                var speed = watch.Length * (watch.Angle(time+1/240f)-watch.Angle(time-1/240f))*120;
                var total = 0.5f*speed*speed + watch.Gravity*watch.Length*(1-Mathf.Cos(watch.Angle(time)));
                if (Mathf.Abs(total/energy-1)>0.002f) throw new Exception("Inconsistent pendulum energy");
            }
            check(watch.Center(0.5f).DistanceTo(watch.Center(0.45f)) >
                8 * left.DistanceTo(watch.Center(0.05f)), "turning point slows and gravity accelerates the watch");
            CheckWatch(watch, size, check);
        }
        foreach (var route in new[] {up,right,burst,twenty,up[..1]})
        {
            var flight = new CyanRebound(route,soul,Vector2.Up,new Rect2(0,0,336,336));
            flight.WindUp(0.2f);
            var parked = flight.Position;
            flight.WindUp(4);
            flight.Advance(4);
            check(flight.Position == parked && flight.Broken == 0 && !flight.Released &&
                parked.DistanceTo(flight.Start) <= 18.01f && parked.DistanceTo(flight.Start)>0 &&
                parked.DistanceTo(flight.Destination)>0, "locked intact until thaw " + route.Length);
            flight.Release();
            flight.Advance(flight.FlightSeconds*0.49f);
            check(flight.Broken==0 && flight.Position!=parked,"real post-thaw travel " + route.Length);
            flight.Advance(flight.FlightSeconds*0.51f+0.001f);
            check(flight.Broken==Math.Min(2,route.Length), "first collision breaks the pair together");
            flight.Advance(2);
            check(flight.Broken==route.Length && flight.Life-flight.LastImpact>1.3f,
                "all relays break once and shards persist");
        }
        foreach (var hz in new[] {30, 60, 75, 120, 144, 240})
        {
            var dt = 1f / hz;
            CheckThaw(check, hz, burst, at);
            var stop = new CyanHitstop();
            var shot = new CyanRebound(burst,at,Vector2.Up,new Rect2(0,0,336,336));
            var other = new CyanRebound(right,soul,Vector2.Right,new Rect2(0,0,336,336));
            var beats = Enumerable.Range(0,burst.Length).Select(shot.ImpactAt)
                .Union(Enumerable.Range(0,right.Length).Select(other.ImpactAt)).Count();
            shot.Release();
            other.Release();
            var paused = 0f;
            var stillFrames = 0;
            var batches = 0;
            for (ulong f = 1; f <= (ulong)(hz * 3); f++)
            {
                var scale = stop.Sample(f,dt,out var held);
                paused += held;
                if (scale == 0) stillFrames++;
                var first = shot.Broken + other.Broken;
                shot.Advance(dt * scale);
                other.Advance(dt * scale);
                if (shot.Broken + other.Broken > first)
                {
                    batches++;
                    // Even a second blade hitting on the same frame shares the stop.
                    stop.Strike(f);
                    stop.Strike(f);
                }
                if (stop.Sample(f,dt,out held) != scale || held != 0)
                    throw new Exception("Hitstop changed on the same process frame");
            }
            check(shot.Broken == 20 && other.Broken == 4 && batches == beats && !stop.Active &&
                Mathf.Abs(paused - batches / 30f) < 0.00001f && stillFrames == batches * (hz / 30) &&
                Mathf.Abs(shot.FlightAge + paused - 3) < 0.00005f,
                $"cyan hitstop at {hz} Hz: {batches}/{beats} batches, {stillFrames} held frames, {paused:F5}s");
        }
        var random = new Random(9324);
        for (var n = 0; n < 500; n++)
        {
            List<CyanTarget> cloud = [zero];
            for (uint i = 1; i <= n % 91; i++)
                cloud.Add(Dot(i, random.Next(-7,8) * 24, random.Next(-7,8) * 24));
            var axis = Vector2.Right.Rotated(n % 8 * Mathf.Pi / 4).Round().Normalized();
            var route = CyanChain.Trace(cloud, zero, axis);
            cloud = [.. cloud.OrderBy(_ => random.Next())];
            if (route.Length > 20 || route.Select(l => l.Target.Key).Distinct().Count() != route.Length
                || CyanLedger.Verify(cloud, default, axis, route) == null)
                throw new Exception("Unstable frozen field " + n);
        }
        check(true, "500 permuted frozen fields preserve the host's decision");

        var blade = new CyanBlade();
        CyanLink[]? Step(bool z, bool x = false, Vector2 dir = default, bool ready = true) =>
            blade.Step(field, soul, ready, z, x, dir);
        check(blade.Travel(true, false, default) && Step(true) == null && !blade.Aiming && Step(false) == null,
            "holding activation and releasing after the intro does not cut");
        Step(false, true);
        Step(true, true);
        check(CyanChain.Matches(blade.Preview, up), "slow already held allows aim, fallback points from soul to bullet");
        for (var i = 0; i < 8; i++)
        {
            var axis = Vector2.Right.Rotated(i * Mathf.Pi / 4);
            Step(true, false, axis);
            Step(true);
            if (!blade.Aiming || !blade.Direction.IsEqualApprox(axis)) throw new Exception("Aim lost");
        }
        Step(true, false, Vector2.Right);
        var preview = blade.Preview;
        check(CyanChain.Matches(preview, right) && ReferenceEquals(Step(false), preview) && Step(false) == null,
            "all eight directions, release returns displayed route exactly once");
        Step(false, false, Vector2.Right);
        Step(true);
        check(Order(Step(false)!,0,8,9,10), "quick tap follows last travel");
        Step(true);
        Step(true, true);
        check(!blade.Aiming && Step(true) == null && Step(false) == null, "slow edge cancels, rising edge required to rearm");
        Step(true);
        blade.Disarm(true, false);
        check(Step(false) == null && Step(true, ready:false) == null && !blade.Aiming, "timeout and empty knives");
        Step(false);
        blade.Step([], soul, true, true, false, default);
        check(Step(true) == null && !blade.Aiming && Step(false) == null, "empty press never auto-locks");
        Step(true, false, Vector2.Up);
        field.RemoveAt(2);
        check(Step(false) == null && !blade.Aiming && CyanLedger.Verify(field, soul, Vector2.Up, up) == null
              && CyanLedger.Verify(field, soul, Vector2.Right, right) != null, "crossed path refused, independent path still valid");
        var forged = right.ToArray();
        forged[2] = forged[2] with { Parent = 0 };
        check(CyanLedger.Verify(field, soul, Vector2.Right, forged) == null &&
              CyanLedger.Verify(field, Vector2.Zero, Vector2.Right, right) == null &&
              CyanLedger.Verify(field, soul, new(float.NaN,0), right) == null, "no changed edges, distant locks or NaN aim");
        var ledger = new CyanLedger();
        check(ledger.Begin(1,1) && !ledger.Begin(1,1) && ledger.Remaining(1) == 2 &&
            ledger.Begin(1,2) && ledger.Spend(1) && ledger.Begin(1,3) && ledger.Spend(1)
            && !ledger.Spend(1) && ledger.Begin(2,1) && ledger.Remaining(2) == 2 && ledger.Spend(2),
            "request numbers advance on refusal, two independent knives per player");
        var network = DanmakuBulletNetworkState.For(new MegaCrit.Sts2.Core.Combat.State());
        network.Accept(new DanmakuBulletResolveNetAction(key, 1, key.Cast.Caster, 1, 0,
            DanmakuHitEffect.None, ApplyDamage: true, Consumes: true), 1);
        check(!network.CanCut(key), "an accepted hit cannot be cut away");
        network.Finish(key, false);
        network.Cut(key);
        check(!network.CanCut(key) && !network.TryRequest(key, 1, 2, true) &&
            !network.TryApply(key, 1, 1, true) && !network.WasApplied(key, 1, 1),
            "cut tombstone prevents late damage without awarding a hit");
    }

    private static void CheckWatch(CyanPendulum pendulum, Vector2 size, Action<bool,string> check)
    {
        const float duration = 4;
        var blade = 0f;
        var first = CyanWatchPose.At(pendulum,0);
        var opposite = CyanWatchPose.At(pendulum,1);
        var min = size.X;
        var max = 0f;
        for (var j=0; j<120; j++)
        {
            var edge = Vector2.FromAngle(j*Mathf.Tau/120)*250;
            min = Math.Min(min,first.Project(edge).X);
            max = Math.Max(max,opposite.Project(edge).X);
        }
        check(min <= 0 && max >= size.X && first == CyanWatchPose.At(pendulum,2),
            $"projected metal case spans {size.X} x {size.Y} on a two-second pendulum");
        for (var j=0; j<=480; j++)
        {
            var t = j/120f;
            var pose = CyanWatchPose.At(pendulum,t);
            var tip = pose.Project(new Vector2(0,-320));
            var angle = CyanWatchPose.KnifeAngle(t,duration);
            var q = CyanWatchPose.Quarters(t,duration);
            if (!tip.IsFinite() || tip.Y >= pose.Center.Y || pose.Slope.Length() >= 0.5f ||
                angle > blade || angle < -Mathf.Tau || (j%120 == 0 && q.X+q.Y+q.Z+q.W != 4-j/120))
                throw new Exception($"Watch attachment, blade or countdown at {t} on {size}");
            blade = angle;
        }
        check(blade == -Mathf.Tau && CyanWatchPose.KnifeAngle(3.90f,duration) == blade,
            "reverse knife locks at twelve before the last arc goes dark");
    }

    private static void CheckThaw(Action<bool, string> check, int hz, CyanLink[] route, Vector2 origin)
    {
        var clock = new CyanHitstop();
        clock.Thaw(0);
        var dt = 1f / hz;
        var elapsed = 0f;
        var lastRate = 0f;
        for (ulong frame = 1; frame <= (ulong)hz; frame++)
        {
            var scale = clock.Sample(frame, dt, out var held);
            if (scale < lastRate - 1e-5f || scale > 1.00001f || scale <= 0 ||
                frame == 1 && scale > 0.15f || clock.InputScale != 1 ||
                Math.Abs(dt - held - dt * scale) > 1e-6f ||
                clock.Sample(frame,dt,out held) != scale || held != 0)
                throw new Exception("Incorrect ramp or duplicate step at " + hz);
            elapsed += dt * scale;
            lastRate = scale;
        }
        check(!clock.NeedsSample && Math.Abs(elapsed - (1 - CyanHitstop.ThawSeconds * 0.44f)) < 1e-5f,
            $"cyan thaw at {hz} Hz: immediate movement, smooth acceleration and full SOUL input");

        clock = new CyanHitstop();
        clock.Thaw(0);
        var shot = new CyanRebound(route, origin, Vector2.Up, new Rect2(0,0,336,336));
        shot.WindUp(0.2f);
        var parked = shot.Position;
        shot.Release();
        var pause = 0f;
        var beats = 0;
        Vector2? firstHit = null;
        for (ulong frame = 1; frame <= (ulong)(hz * 2); frame++)
        {
            var step = dt * clock.Sample(frame,dt,out _);
            pause += dt * (1 - clock.InputScale);
            var before = shot.Broken;
            for (var i = 1; i < route.Length; i++)
            {
                var age = Math.Min(shot.FlightAge + step, shot.ImpactAt(i));
                var point = CyanFixture.Rings((int)route[i].Target.Key.Ordinal,46 + age*30);
                shot.Track(i,point);
            }
            shot.Advance(step);
            if (frame == 1 && (shot.Position == parked || shot.Destination == route[1].Target.Center))
                throw new Exception("Starter or incoming target did not resume");
            if (shot.Broken > before)
            {
                for (var i = before; i < shot.Broken; i++)
                {
                    var ordinal = route[Math.Max(i,1)].Target.Key.Ordinal;
                    var expected = CyanFixture.Rings((int)ordinal,46 + shot.ImpactAt(i)*30);
                    if (shot.ImpactPoint(i).DistanceTo(expected) > 0.001f)
                        throw new Exception("Impact missed its moving target");
                }
                firstHit ??= shot.ImpactPoint(0);
                clock.Strike(frame);
                beats++;
            }
        }
        shot.Track(1, new Vector2(-1,-1));
        check(shot.Broken == route.Length && shot.ImpactPoint(1) == firstHit && shot.Position == firstHit &&
              firstHit != route[1].Target.Center && Math.Abs(pause - beats / 30f) < 1e-5f &&
              Math.Abs(shot.FlightAge + pause + 0.44f * CyanHitstop.ThawSeconds - 2) < 0.00005f,
            $"cyan pursuit at {hz} Hz: moving relays, fixed impact positions and independent one-frame pauses");
    }

    private static void CheckSoundCues(Action<bool, string> check)
    {
        var heard = new List<string>();
        void Play(string file, float gain)
        {
            if (gain is <= 0 or > 1 || !CyanSoundCues.Files.Contains(file))
                throw new Exception("Invalid cyan sound " + file);
            heard.Add(file);
        }

        var empty = new CyanSoundCues(Play);
        empty.Tick(false, false, 20);
        empty.Countdown(0.2f);
        empty.Thaw();
        empty.Accept(true, 0);
        check(heard.Count == 0, "preview, timeout and late confirmation do not replay a blade");

        var late = new CyanSoundCues(Play);
        late.Countdown(0.2f);
        late.Accept(true, 0.05f);
        late.Countdown(0.03f);
        late.Thaw();
        late.Tick(true, true, 1);
        check(heard.SequenceEqual(["cyan_cut.wav", "cyan_thaw.wav", "cyan_finish.wav"]),
            "last-frame single hit skips missed intake and has exactly one finish");

        heard.Clear();
        var two = new CyanSoundCues(Play);
        two.Accept(true, 2);
        two.Accept(true, 1);
        two.Countdown(0.21f);
        check(heard.SequenceEqual(["cyan_cut.wav","cyan_return.wav"]), "confirmed cuts use opposite stereo passes");
        two.Countdown(0.200003f);
        two.Countdown(0.15f);
        two.Thaw();
        two.Thaw();
        for (var i = 0; i < 9; i++)
        {
            int shown = i < 4 ? i : i + 1;
            two.Tick(true, i == 8, shown);
            two.Tick(false, false, shown);
        }
        two.Tick(false, false, 12);
        two.Tick(false, false, 16);
        two.Tick(false, false, 20);
        two.Tick(false, false, 4);
        two.Tick(true, true, 20);
        check(heard.Count == 18 && heard.Distinct().Count() == 18 &&
            heard[2] == "cyan_draw.wav" && heard[3] == "cyan_thaw.wav" &&
            heard.TakeLast(4).SequenceEqual(["cyan_finish.wav","cyan_twelve.wav","cyan_sixteen.wav","cyan_twenty.wav"]),
            "shared intake, nine impact batches and five distinct counter accents with no repeated finisher");

        heard.Clear();
        var deep = new CyanSoundCues(Play);
        deep.Accept(false, 2);
        deep.Accept(true, 2);
        deep.Thaw();
        for (var i = 1; i < 20; i++) deep.Tick(true, i == 19, i);
        check(heard[1] == "cyan_cut.wav" && heard.Count(x => x.StartsWith("cyan_link")) == 18 &&
            heard.Count(x => x == "cyan_finish.wav") == 1, "long chains extend the heavy hits, remote shots keep the local stereo order");

        var gains = new List<float>();
        var burst = new CyanSoundCues((_, gain) => gains.Add(gain));
        for (int i = 0; i < 6; i++) burst.Accept(false, 2);
        burst.Accept(true, 2);
        burst.Accept(true, 1.95f);
        check(gains.Count == 8 && gains[0] == 0.28f && gains.Take(6).Sum() < 0.46f &&
            gains[6] == 1 && gains[7] == 0.67f, "coincident blade confirmations preserve first local cut and limit overlap");
        burst.Accept(false, 1.88f);
        burst.Accept(false, 1.68f);
        check(gains[8] is > 0.035f and < 0.28f && gains[9] == 0.28f, "remote blade gain recovers gradually");
    }
}
