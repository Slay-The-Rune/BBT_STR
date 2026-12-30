namespace BBT_STR.Combat.Patterns;

internal enum BoxingStyle { Study, Pressure, Cover }

// Everything that can influence the next exchange is chosen before the bell.
// Sides are in screen coordinates. A positive hand bit is the construct's left.
internal readonly record struct BoxingPlan(int Hands, BoxingStyle Style = BoxingStyle.Study,
    int CoverSide = 0, int FollowPattern = 0, int DelayedPunch = -1, int FeintPunch = -1)
{
    internal int Side(int index) => (Hands & (1 << Math.Max(0, index))) == 0 ? -1 : 1;

    internal bool WeaveAfter(BoxingMove move, int index)
    {
        if (move != BoxingMove.Fast) return index is 0 or 1;
        return Style switch
        {
            BoxingStyle.Pressure => index is 1 or 2, // open with two consecutive jabs
            BoxingStyle.Cover => index is 0 or 1 or 2,
            _ => index is 0 or 2
        };
    }
}

// Only resolved contacts count. No sampling of physical keys, elapsed wall
// time, HP deltas or preview frames. Value copies keep hint lookahead isolated.
internal struct BoxingReport
{
    internal int HitsTaken, Counters, Clean, Finishes, Blocks, Whiffs, Dodges;
    internal int Lead, Target, Follow, EarlyDodges;
    internal int FirstIntercept;
    private int _previousHand;

    internal void Observe(BoxingImpact impact, int hand, int side, int combo, int dodgeSide, int dodgeAge, int exchange)
    {
        switch (impact)
        {
            case BoxingImpact.Hurt:
                HitsTaken++;
                Target += side * 2;
                break;
            case BoxingImpact.Dodge:
                Dodges++;
                Target += dodgeSide;
                if (dodgeAge >= 9) EarlyDodges++;
                break;
            case BoxingImpact.Counter:
                if (Counters == 0) FirstIntercept = exchange + 1;
                Counters++;
                Lead += hand * 2;
                Target -= side * 2;
                break;
            case BoxingImpact.Guard:
                Blocks++;
                Lead += hand;
                break;
            case BoxingImpact.Evaded:
                Whiffs++;
                Lead += hand;
                break;
            case BoxingImpact.Clean:
                Clean++;
                if (combo <= 1) Lead += hand;
                // Learn the transition from the first to the second punch.
                // It is the only continuation the opponent will try to read.
                if (combo == 2) Follow += hand == _previousHand ? 1 : -1;
                if (combo == 3) Finishes++;
                _previousHand = hand;
                break;
        }
    }

    internal readonly int Advantage
    {
        get
        {
            int offense = 3 * HitsTaken + 2 * Blocks + Math.Min(Whiffs, 3);
            if (Dodges >= 2 && Clean + Counters == 0) offense += 2;
            return offense - 4 * Counters - 2 * Clean - 3 * Finishes;
        }
    }
}

// One memory per construct in this combat. Its confidence belongs to the
// machine, while an individual pilot's habits do not transfer to a teammate.
internal sealed class BoxingMemory
{
    private readonly record struct Habits(int Lead, int Target, int Follow, int Early, int Intercept);
    private readonly Dictionary<ulong, Habits> _habits = [];
    private int _confidence;
    private int _lastRound = -1;

    private static int Update(int history, int sample) => Math.Clamp(history / 2 + sample, -6, 6);

    internal void Learn(int turn, ulong pilot, in BoxingReport report)
    {
        if (turn <= _lastRound) return;
        _lastRound = turn;
        _confidence = Update(_confidence, report.Advantage);
        var old = _habits.GetValueOrDefault(pilot);
        _habits[pilot] = new(Update(old.Lead, report.Lead), Update(old.Target, report.Target),
            Update(old.Follow, 2 * report.Follow), Update(old.Early, report.EarlyDodges), report.FirstIntercept);
    }

    internal BoxingPlan Prepare(ulong pilot, BoxingMove move, int hands)
    {
        if (_lastRound < 0) return new(hands);
        var style = _confidence switch
        {
            >= 2 => BoxingStyle.Pressure,
            <= -2 => BoxingStyle.Cover,
            _ => BoxingStyle.Study
        };
        var habits = _habits.GetValueOrDefault(pilot);
        int guard = Math.Sign(habits.Lead);
        int aim = Math.Sign(habits.Target);
        if (aim == 0) aim = -guard;
        int feint = -1;
        if (style == BoxingStyle.Cover)
        {
            // Bait the same place in the series that was intercepted.
            // Without that observation draw a slot from the cast seed.
            int count = BoxingRound.HitCount(move);
            feint = habits.Intercept > 0 ? Math.Min(habits.Intercept, count) - 1 : (hands >> 1) % count;
            if (guard == 0) guard = (hands & (1 << feint)) == 0 ? 1 : -1;
            hands = SetSide(hands, feint, -guard);
        }
        if (aim != 0)
        {
            hands = SetSide(hands, feint == 0 ? 1 : 0, aim);
            if (style == BoxingStyle.Pressure)
                hands = SetSide(hands, move == BoxingMove.Fast ? 2 : 1, aim);
        }

        // Against an early evasive habit hold one chamber for eleven more
        // ticks, including the warning delay. No change to the active box.
        int delayed = habits.Early >= 2 ? 1 : -1;
        return new(hands, style, guard, Math.Sign(habits.Follow), delayed, feint);
    }

    private static int SetSide(int hands, int index, int side) =>
        side > 0 ? hands | (1 << index) : hands & ~(1 << index);
}
