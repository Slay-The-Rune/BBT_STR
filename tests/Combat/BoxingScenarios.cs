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

        var lesson = Play(BoxingMove.Ready);
        int first = lesson.Beats[0], second = lesson.Beats[1];
        check(lesson.Taken == 0, "guard lesson never harms the pilot");
        check(Play(BoxingMove.Ready,(first-18, Left),(second-18, Right)).Connected == 2,
            "practice rewards reading the exposed side");
        check(Play(BoxingMove.Ready,(first-18, Right),(second-18, Left)).Connected == 0, "covered fists block");
        var idle = Play(BoxingMove.Fast);
        int jab = idle.Beats[0], follow = idle.Beats[1];
        check(idle.Taken == 2 && idle.Connected == 0, "idle pilot takes both original jabs");
        check(Play(BoxingMove.Fast,(jab-5,SlipRight),(follow-4,SlipLeft)).Taken == 0, "slip away from both fists");
        check(Play(BoxingMove.Fast,(jab-5,SlipLeft),(follow-4,Lean)).Taken == 2, "wrong direction leaves the pilot exposed");
        check(Play(BoxingMove.Fast,(jab-21,SlipRight),(follow-1,SlipLeft)).Taken == 2, "early and late dodges fail");
        var early = Play(BoxingMove.Fast,(jab-17,Left),(jab-8,Right),(follow-16,Right),(follow-7,Left));
        check(early.Connected == 4 && early.Taken == 0, "counter interrupts and allows an opposite follow up");
        var late = Play(BoxingMove.Fast,(jab-5,Left),(follow-3,Right));
        check(late.Taken == 2 && late.Connected == 0, "interrupt cancels in-flight glove with no late damage");
        check(Play(BoxingMove.Fast,(jab-BoxingRound.Contact,Left)).Taken == 2, "committed incoming punch wins simultaneous contact");
        int sweep = new BoxingRound(BoxingMove.Heavy, 0).Beats[0];
        var counter = Play(BoxingMove.Heavy,(sweep-14, Left),(sweep-8, Right),(sweep+3, Left));
        check(counter.Connected == 3 && counter.Taken == 0, "heavy counter, buffered second hand, third strike");
        var dodge = Play(BoxingMove.Heavy,(sweep-5,Lean),(sweep+2,Right),(sweep+11,Left),(sweep+20,Right));
        check(dodge.Taken == 0 && dodge.Connected == 3, "lean under sweep and strike during recovery");
        check(Play(BoxingMove.Heavy,(sweep-5,SlipLeft)).Taken == 1, "a side slip cannot escape the sweep");
        check(Play(BoxingMove.Heavy,(sweep-14,Right)).Taken == 1, "the raised glove blocks a wrong-side counter");
        var prediction = new BoxingRound(BoxingMove.Heavy, 2);
        var gold = new List<int>();
        var lean = new List<int>();
        while (!prediction.Finished)
        {
            if (prediction.Predict(Left) == BoxingImpact.Counter) gold.Add(prediction.Frame+1);
            if (prediction.Predict(Lean) == BoxingImpact.Dodge) lean.Add(prediction.Frame+1);
            prediction.Step(None);
        }
        check(gold.SequenceEqual(Enumerable.Range(sweep - 16 - BoxingRound.Contact, 15)), "gold prompt anticipates a seven-tick punch");
        check(lean.SequenceEqual(Enumerable.Range(sweep-11,10)), "lean prompts describe input time");
        var effects = new BoxingRound(BoxingMove.Fast, 0);
        for (int f = 0; f <= jab-8; f++) effects.Step(f == jab-17 ? Left : f == jab-8 ? Right : None);
        check(effects.Hand == 1 && effects.ImpactHand == -1 && effects.LastImpact == BoxingImpact.Counter,
            "previous hit stays on the struck cheek during the next punch");
        check(Play(BoxingMove.Heavy,(sweep-14,Left),(sweep-8,Right),(sweep-6,Left)).Connected == 2,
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
                  a.Connected <= 4 && a.Length <= BoxingRound.MaxFrames, "repeatable boxing exchange " + cycle);
        }
    }
}
