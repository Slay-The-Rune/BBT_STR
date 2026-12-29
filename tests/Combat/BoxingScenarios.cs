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

        check(Play(BoxingMove.Ready).Taken == 0, "guard lesson never harms the pilot");
        check(Play(BoxingMove.Ready,(20, Left),(72, Right)).Connected == 2,
            "practice rewards reading the exposed side");
        check(Play(BoxingMove.Ready,(20, Right),(72, Left)).Connected == 0, "covered fists block");
        var idle = Play(BoxingMove.Fast);
        check(idle.Taken == 2 && idle.Connected == 0, "idle pilot takes both original jabs");
        check(Play(BoxingMove.Fast,(42,SlipRight),(99,SlipLeft)).Taken == 0, "slip away from both fists");
        check(Play(BoxingMove.Fast,(42,SlipLeft),(99,Lean)).Taken == 2, "wrong direction leaves the pilot exposed");
        check(Play(BoxingMove.Fast,(26,SlipRight),(102,SlipLeft)).Taken == 2, "early and late dodges fail");
        var early = Play(BoxingMove.Fast,(30,Left),(39,Right),(87,Right),(96,Left));
        check(early.Connected == 4 && early.Taken == 0, "counter interrupts and allows an opposite follow up");
        var late = Play(BoxingMove.Fast,(42,Left),(100,Right));
        check(late.Taken == 2 && late.Connected == 0, "interrupt cancels in-flight glove with no late damage");
        check(Play(BoxingMove.Fast,(40,Left)).Taken == 2, "committed incoming punch wins simultaneous contact");
        var counter = Play(BoxingMove.Heavy,(49, Left),(55, Right),(66, Left));
        check(counter.Connected == 3 && counter.Taken == 0, "heavy counter, buffered second hand, third strike");
        var dodge = Play(BoxingMove.Heavy,(58,Lean),(65,Right),(74,Left),(83,Right));
        check(dodge.Taken == 0 && dodge.Connected == 3, "lean under sweep and strike during recovery");
        check(Play(BoxingMove.Heavy,(58,SlipLeft)).Taken == 1, "a side slip cannot escape the sweep");
        check(Play(BoxingMove.Heavy,(49,Right)).Taken == 1, "the raised glove blocks a wrong-side counter");
        var prediction = new BoxingRound(BoxingMove.Heavy, 2);
        var gold = new List<int>();
        var lean = new List<int>();
        while (!prediction.Finished)
        {
            if (prediction.Predict(Left) == BoxingImpact.Counter) gold.Add(prediction.Frame+1);
            if (prediction.Predict(Lean) == BoxingImpact.Dodge) lean.Add(prediction.Frame+1);
            prediction.Step(None);
        }
        check(gold.SequenceEqual(Enumerable.Range(48,7)), "gold prompt anticipates a seven-tick punch");
        check(lean.SequenceEqual(Enumerable.Range(52,10)), "lean prompts describe input time");
        var effects = new BoxingRound(BoxingMove.Fast, 0);
        for (int f = 0; f <= 39; f++) effects.Step(f == 30 ? Left : f == 39 ? Right : None);
        check(effects.Hand == 1 && effects.ImpactHand == -1 && effects.LastImpact == BoxingImpact.Counter,
            "previous hit stays on the struck cheek during the next punch");
        check(Play(BoxingMove.Heavy,(49,Left),(55,Right),(57,Left)).Connected == 2,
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
            check(a.Connected == b.Connected && a.Taken == b.Taken && a.Taken <= 2 &&
                  a.Connected <= 4 && a.Length < BoxingRound.MaxFrames, "repeatable boxing exchange " + cycle);
        }
    }
}
