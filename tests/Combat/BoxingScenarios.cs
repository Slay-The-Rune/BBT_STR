using BBT_STR.Combat.Patterns;
using static BBT_STR.Combat.Patterns.BoxingKey;

internal static class BoxingScenarios
{
    internal static void Run(Action<bool,string> check)
    {
        static BoxingRound Play(BoxingMove move, params (int,BoxingKey)[] route)
        {
            var round = new BoxingRound(move, 0);
            while (!round.Finished)
                round.Step(route.FirstOrDefault(cmd => cmd.Item1 == round.Frame+1).Item2);
            return round;
        }

        foreach (var move in Enum.GetValues<BoxingMove>())
        {
            var round = Play(move);
            check(round.Taken == (move == BoxingMove.Fast ? 4 : 3) && round.EvadeAttempts == 2,
                "idle pilot sees full combination and two weaves " + move);
            check(round.Taken == BoxingRound.HitCount(move), "intent count " + move);
            for (int cycle = 0; cycle <= 3; cycle++)
            {
                var stopped = new BoxingRound(move, cycle);
                int flashes = 0;
                while (!stopped.Finished)
                {
                    bool start = stopped.ToBeat == stopped.Tell;
                    if (start) flashes++;
                    stopped.Step(!start ? None : stopped.Side < 0 ? Left : Right);
                }
                check(flashes == round.Taken && stopped.Connected == flashes && stopped.Taken == 0 &&
                    stopped.EvadeAttempts == 2, "each interruption cancels only one attack " + move);
            }
        }

        var opener = new BoxingRound(BoxingMove.Ready, 0);
        check(opener.OpponentHand == ConstructHand.Left && opener.Side == 1 &&
            new BoxingRound(BoxingMove.Ready, 1).Side == -1, "construct's left appears on screen right");
        int first = opener.Beats[0];
        check(Play(BoxingMove.Ready,(first-18,Left)).Connected == 0, "covered side blocks");
        check(Play(BoxingMove.Ready,(first-opener.Tell-7,Right)).Connected == 1, "first frame of lean");
        check(Play(BoxingMove.Ready,(first-opener.Drive-8,Right)).Connected == 1, "last frame of hold");
        check(Play(BoxingMove.Ready,(first-opener.Drive-7,Right)).Taken == 3, "drive closes the counter");

        var fast = new BoxingRound(BoxingMove.Fast, 0);
        int jab = fast.Beats[0], follow = fast.Beats[1];
        check(Play(BoxingMove.Fast,(jab-5,SlipRight),(follow-4,SlipLeft),
            (fast.Beats[2]-5,SlipLeft),(fast.Beats[3]-4,SlipRight)).Taken == 0, "slip the double jab");
        check(Play(BoxingMove.Fast,(jab-5,SlipLeft),(follow-4,Lean)).Taken == 4, "wrong direction");
        check(Play(BoxingMove.Fast,(jab-21,SlipRight),(follow-1,SlipLeft)).Taken == 4, "early and late dodges");
        var early = Play(BoxingMove.Fast,(jab-17,Left),(jab-8,Right),(follow-16,Right),(follow-7,Left));
        check(early.Connected == 4 && early.Taken == 2, "counter and opposite follow-up");
        var late = Play(BoxingMove.Fast,(jab-5,Left),(follow-3,Right));
        check(late.Taken == 4 && late.Connected == 0, "hurt cancels in-flight glove");
        check(Play(BoxingMove.Fast,(jab-BoxingRound.Contact,Left)).Taken == 4, "enemy wins simultaneous contact");

        for (int f = 0; f <= jab+25; f++)
            fast.Step(f == jab-5 ? SlipRight : f == jab+18 ? Left : None);
        check(fast.EvadeStart == jab+18 && fast.EvadeSide == 1 && fast.Impact == BoxingImpact.Evaded &&
            fast.Connected == 0 && fast.PauseFrames == 0, "weave vacates the original lane without a hitstop");
        var caught = Play(BoxingMove.Fast,(jab-5,SlipRight),(jab+25,Right));
        var miss = Play(BoxingMove.Fast,(jab-5,SlipRight),(jab+25,Left));
        check(caught.Connected == 1 && miss.Connected == 0, "committed weave can be caught on destination side");

        int sweep = new BoxingRound(BoxingMove.Heavy, 0).Beats[^1];
        var counter = Play(BoxingMove.Heavy,(sweep-19,Right),(sweep-13,Left),(sweep-2,Right));
        check(counter.Connected == 3 && counter.Taken == 2, "heavy counter, buffered second hand, third strike");
        var dodge = Play(BoxingMove.Heavy,(sweep-5,Lean),(sweep+2,Right),(sweep+11,Left),(sweep+20,Right));
        check(dodge.Taken == 2 && dodge.Connected == 3, "lean under sweep and strike during recovery");
        check(Play(BoxingMove.Heavy,(sweep-5,SlipLeft)).Taken == 3, "a side slip cannot escape the sweep");
        var prediction = new BoxingRound(BoxingMove.Heavy, 2);
        var gold = new List<int>();
        var lean = new List<int>();
        while (!prediction.Finished)
        {
            if (prediction.IsSweep && prediction.Predict(Right) == BoxingImpact.Counter) gold.Add(prediction.Frame+1);
            if (prediction.Predict(Lean) == BoxingImpact.Dodge) lean.Add(prediction.Frame+1);
            prediction.Step(None);
        }
        check(gold.SequenceEqual(Enumerable.Range(sweep-36,20)), "gold prompt accounts for seven ticks of travel");
        check(lean.SequenceEqual(Enumerable.Range(sweep-11,10)), "lean prompts describe input time");
        var effects = new BoxingRound(BoxingMove.Fast, 0);
        for (int f = 0; f <= jab-8; f++) effects.Step(f == jab-17 ? Left : f == jab-8 ? Right : None);
        check(effects.Hand == 1 && effects.ImpactHand == -1 && effects.LastImpact == BoxingImpact.Counter,
            "previous hit stays on the struck cheek during the next punch");
        check(Play(BoxingMove.Heavy,(sweep-19,Right),(sweep-13,Left),(sweep-11,Right)).Connected == 2,
            "a same-hand mash does not discard a legal buffered switch");
        for (int cycle = 0; cycle < 6; cycle++)
        {
            var a = new BoxingRound(BoxingMove.Fast, cycle);
            var b = new BoxingRound(BoxingMove.Fast, cycle);
            var random = new Random(806+cycle);
            while (!a.Finished)
            {
                var key = (BoxingKey)random.Next(6);
                if (a.Step(key) != b.Step(key) || a.PauseFrames != b.PauseFrames)
                    throw new Exception("boxing tape diverged");
            }
            check(a.Connected == b.Connected && a.Taken == b.Taken && a.Taken <= 4 &&
                  a.EvadeAttempts == 2 && a.Connected <= 10 && a.Length <= BoxingRound.MaxFrames,
                  "repeatable boxing exchange " + cycle);
        }
    }
}
