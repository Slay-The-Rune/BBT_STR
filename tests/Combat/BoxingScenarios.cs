using BBT_STR.Combat.Patterns;
using static BBT_STR.Combat.Patterns.BoxingKey;

internal static class BoxingScenarios
{
    internal static void Run(Action<bool,string> check)
    {
        static BoxingRound Until(BoxingRound round, int frame)
        {
            while (!round.Finished && round.Frame < frame) round.Step(None);
            return round;
        }

        foreach (var move in Enum.GetValues<BoxingMove>())
        {
            var idle = Until(new(move, 0b0101), BoxingRound.MaxFrames);
            check(idle.Finished && idle.Taken == BoxingRound.HitCount(move) && idle.EvadeAttempts == 2,
                "full set of attacks and defensive steps " + move);
            check(idle.Frame < BoxingRound.RoundTicks, "deck ends without waiting for timeout");
            var counters = new BoxingRound(move, 0b0110);
            while (!counters.Finished)
            {
                var key = counters.Telegraph && counters.AttackAge == 3
                    ? (counters.Side < 0 ? Left : Right) : None;
                counters.Step(key);
            }
            check(counters.Taken == 0 && counters.Connected == idle.Taken && counters.EvadeAttempts == 2,
                "intercept cancels only the current strike " + move);
        }

        var start = new BoxingRound(BoxingMove.Ready, 1);
        check(start.OpponentHand == ConstructHand.Left && start.Side == 1, "construct left is screen right");
        var first = Until(start, 6);
        check(first.Predict(Right) == BoxingImpact.Counter && first.Predict(Left) == BoxingImpact.Evaded,
            "counter exposed cheek, miss vacated side");
        first.Step(Right);
        first.Step(None);
        first.Step(None);
        check(first.Connected == 0 && first.Pilot.ContactNext, "three approach poses");
        check(first.Step(None) == BoxingImpact.Counter && first.Connected == 1, "fourth pose hits");
        var flash = Until(start,17);
        check(flash.IsFlash && flash.Predict(Right) != BoxingImpact.Counter, "flash leaves time to dodge");
        check(Until(start,19).IsDrive && Until(start,22).Taken == 1, "jab hits on the fourth forward step");
        var quick = new BoxingRound(BoxingMove.Fast,0);
        check(Until(quick,8).IsFlash && Until(quick,14).IsDrive, "first rapid punch has longer tell");
        while (quick.Exchange < 1 && !quick.Finished) quick.Step(None);
        check(quick.Launch == 12, "later rapid punches launch on twelve");

        var tap = new BoxingPilot();
        var hold = new BoxingPilot();
        for (int f = 0; f <= 4; f++)
        {
            tap.Step(f,f == 0 ? SlipLeft : None,true);
            hold.Step(f,(f == 0 ? SlipLeft : None) | HoldLeft,true);
        }
        check(!tap.Avoiding && hold.Avoiding, "holding extends the protected part of the slip");
        check(!hold.Clears(1,true,5), "side slip cannot duck a hook");
        var duck = new BoxingPilot();
        duck.Step(0,Lean,true);
        check(duck.Clears(1,true,0) && duck.Clears(1,false,0), "duck passes under either attack");
        duck.Hurt(1,1);
        for (int f = 2; f < 12; f++) duck.Step(f,None,true);
        check(duck.Action == PilotAction.Hurt, "eleven ticks of hurt");
        duck.Step(12,Left,true);
        check(duck.Action == PilotAction.Punch && duck.Clears(1,true,18) && !duck.Clears(1,true,19),
            "hurt recovery precedes end of protection");

        static int ReturnTick(BoxingImpact result, BoxingKey next)
        {
            var pilot = new BoxingPilot();
            for (int i = 0; i < 50; i++)
            {
                pilot.Step(i,i == 0 ? Left : i > 3 ? next : None,true);
                if (i > 0 && pilot.Action == PilotAction.Punch && pilot.Age == 0) return i;
                if (pilot.AtContact) pilot.Resolve(result);
            }
            return -1;
        }
        check(ReturnTick(BoxingImpact.Clean,Left) == ReturnTick(BoxingImpact.Clean,Right),
            "return to stance unlocks either hand");
        check(ReturnTick(BoxingImpact.Guard,Right) - ReturnTick(BoxingImpact.Clean,Right) == 6,
            "blocked punch stays on the guard six ticks longer");

        var chase = Until(start,16);
        chase.Step(SlipLeft);
        chase = Until(chase,32);
        check(chase.LastImpact == BoxingImpact.Dodge && chase.Taken == 0, "clear the entire contact");
        for (int hit = 0; hit < 3; hit++)
        {
            chase.Step(hit == 1 ? Right : Left);
            chase = Until(chase,chase.Frame+10);
        }
        check(chase.Connected == 3 && chase.State == BoxerState.Knockback, "clean third blow ends the chain");

        for (int mask = 0; mask < 16; mask++)
        {
            var a = new BoxingRound(BoxingMove.Fast,mask);
            var b = a;
            var random = new Random(806+mask);
            while (!a.Finished)
            {
                var key = (BoxingKey)random.Next(256);
                a.Hints();
                if (a.Step(key) != b.Step(key) || a.State != b.State || a.Pilot.Travel != b.Pilot.Travel)
                    throw new Exception("hint prediction changed the input replay");
            }
            check(a.Connected == b.Connected && a.Taken == b.Taken && a.Taken <= 4 &&
                  a.EvadeAttempts == 2 && a.Frame + 1 < BoxingRound.MaxFrames, "repeatable exchange " + mask);
        }
    }
}
