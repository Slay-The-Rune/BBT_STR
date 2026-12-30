namespace BBT_STR.Combat.Patterns;

internal enum BoxingKey : byte { None, Left, Right, SlipLeft, SlipRight, Lean }
internal enum BoxingMove { Ready = 181, Fast, Heavy }
internal enum BoxingImpact { None, Guard, Clean, Counter, Dodge, Hurt, Evaded }
internal enum ConstructHand { Left = -1, Right = 1 }

/// Both fighters use the same 30-frame action clips played at ActionSpeed.
/// The round schedule is independent of the clip rate.
/// Choreography uses the construct's hands. Inputs and poses use screen space.
internal struct BoxingRound
{
    internal const int BaseDamage = 4;
    internal const float ActionSpeed = 1.33f * 1.20f;
    internal const float ActionHz = 30f * ActionSpeed;
    private const float RoundScale = 1.5f;
    private const float ScheduleScale = RoundScale * ActionSpeed;
    internal const int MaxFrames = (int)(144 * ScheduleScale + 1);
    internal const int Contact = 7;
    internal readonly BoxingMove Move;
    internal readonly int Length;
    internal readonly float DurationTicks;
    internal readonly int[] Beats;
    private readonly int _tighten;
    private readonly bool _mirror;
    private int _exchange = -1;
    private int _hits;
    private bool _stopped;
    private bool _slipped;
    private BoxingKey _queued;
    private int _expires;
    private int _lastStrike = -100;
    private int _hand;
    private int _locked;
    private int _dodge = -100;
    private int _dodgeSide;
    private int _lastContact = -100;
    private int _cancelled = -100;
    private int _broken = -100;
    private int _playerHit = -100;
    internal int EvadeStart { get; private set; } = -100;
    internal int EvadeSide { get; private set; }
    internal int EvadeCaught { get; private set; } = -100;
    internal int EvadeAttempts { get; private set; }

    internal int Frame { get; private set; } = -1;
    internal int LeftStart { get; private set; } = -100;
    internal int RightStart { get; private set; } = -100;
    internal int DodgeStart => _dodge;
    internal int DodgeSide => _dodgeSide;
    internal int Cancelled => _cancelled;
    internal int PlayerHit => _playerHit;
    internal int Broken => _broken;
    internal int Hand => _hand;
    internal int ImpactHand { get; private set; }
    internal int ImpactSide { get; private set; }
    internal bool MayHitNext => Frame + 1 == _lastStrike + Contact || (ToBeat == 1 && !_stopped);
    internal int ContactAge => Frame - _lastContact;
    // L-R-L for the opener and heavy round. The quick R-L-L-R pair
    // doubles up on one side. Mirror the entire combination each cycle.
    internal ConstructHand OpponentHand
    {
        get
        {
            bool left = Move == BoxingMove.Fast ? _exchange is 1 or 2 : _exchange != 1;
            return left != _mirror ? ConstructHand.Left : ConstructHand.Right;
        }
    }
    internal int Side => -(int)OpponentHand;
    internal int ToBeat => Beats[Math.Max(0, _exchange)] - Frame;
    internal int Exchange => _exchange;
    internal bool Stopped => _stopped;
    internal bool Slipped => _slipped;
    internal bool Finished => Frame + 1 >= Length;
    // Do not charge a full action tick for the fractional tail of a round.
    internal float NextCost => Frame + 2 == Length ? DurationTicks - (Length - 1) : 1f;
    internal BoxingImpact Impact { get; private set; }
    internal BoxingImpact LastImpact { get; private set; }
    internal int PauseFrames { get; private set; }
    internal int Connected { get; private set; }
    internal int Taken { get; private set; }

    // Keep round duration independent of the speed of individual movements.
    private static int At(int tick) => (int)MathF.Round(tick * ScheduleScale);

    internal BoxingRound(BoxingMove move, int cycle)
    {
        Move = move;
        _mirror = (cycle & 1) != 0;
        _tighten = Math.Clamp(cycle, 0, 3);
        Beats = Schedule(move, _tighten);
        DurationTicks = (move switch
        {
            BoxingMove.Ready => 118,
            BoxingMove.Fast => 144 - 3 * _tighten,
            _ => 114
        }) * ScheduleScale;
        Length = (int)MathF.Ceiling(DurationTicks);
    }

    private static int[] Schedule(BoxingMove move, int tighten) => move switch
    {
        BoxingMove.Ready => [At(23), At(60), At(97)],
        BoxingMove.Fast => [At(20), At(59 - tighten), At(82 - 2 * tighten), At(121 - 3 * tighten)],
        _ => [At(21), At(56), At(93)]
    };

    internal static int HitCount(BoxingMove move) => Schedule(move, 0).Length;
    private bool SweepAt(int index) => Move == BoxingMove.Heavy && index == Beats.Length - 1;
    private int TellAt(int index) => (Move switch
    {
        BoxingMove.Ready => 34,
        BoxingMove.Fast => 27,
        _ => SweepAt(index) ? 38 : 29
    }) - _tighten;
    internal bool IsSweep => SweepAt(_exchange);
    internal int Tell => TellAt(_exchange);
    internal int Drive => IsSweep ? 9 : 6;
    internal int Recovery => IsSweep ? 32 : 22;
    internal bool Telegraph => _exchange >= 0 && !_stopped && ToBeat > 0 && ToBeat <= Tell;
    internal bool CanCounter => Telegraph && ToBeat > Drive;
    internal bool Vulnerable => (_slipped || _stopped) && _hits < (IsSweep ? 3 : Move == BoxingMove.Fast ? 2 : 1)
        && Frame - _broken <= Recovery;
    // The HUD is sampled after Step. Predict an input on the next step,
    // including recovery, the four-step buffer and outstanding punches.
    // The value copy shares only the immutable beat schedule.
    internal BoxingImpact Predict(BoxingKey key)
    {
        if (Finished || key == BoxingKey.None) return BoxingImpact.None;
        bool evade = key >= BoxingKey.SlipLeft;
        if (evade && (!Telegraph || ToBeat > 16)) return BoxingImpact.None;
        var probe = this;
        for (int i = 0; i <= 15 && !probe.Finished; i++)
        {
            var result = probe.Step(i == 0 ? key : BoxingKey.None);
            if (probe._exchange != _exchange || result == BoxingImpact.Hurt) break;
            if (evade && result == BoxingImpact.Dodge && probe._dodge > Frame) return result;
            if (!evade && probe._lastStrike > Frame && probe.Hand == (key == BoxingKey.Left ? -1 : 1)
                && probe.Frame - probe._lastStrike == Contact)
                return result;
        }
        return BoxingImpact.None;
    }

    internal int Hints()
    {
        var left = Predict(BoxingKey.Left);
        var right = Predict(BoxingKey.Right);
        var guard = 0;
        if (Frame - _lastStrike < Contact)
        {
            var flight = this;
            while (!flight.Finished && flight.Frame - _lastStrike < Contact)
                if (flight.Step(BoxingKey.None) == BoxingImpact.Guard) guard = 32;
        }
        var evade = IsSweep ? BoxingKey.Lean :
            Side < 0 ? BoxingKey.SlipRight : BoxingKey.SlipLeft;
        return guard | (left == BoxingImpact.Counter ? 1 : 0) | (right == BoxingImpact.Counter ? 2 : 0) |
            (left == BoxingImpact.Clean ? 4 : 0) | (right == BoxingImpact.Clean ? 8 : 0) |
            (Predict(evade) == BoxingImpact.Dodge ? 16 : 0);
    }

    internal BoxingKey Prefer(BoxingKey current, BoxingKey next)
    {
        if (next == BoxingKey.None || next == current) return current;
        if (next >= BoxingKey.SlipLeft || current == BoxingKey.None) return next;
        if (current >= BoxingKey.SlipLeft) return current;
        return (next == BoxingKey.Left ? -1 : 1) != Hand ? next : current;
    }

    internal BoxingImpact Step(BoxingKey key)
    {
        Impact = BoxingImpact.None;
        PauseFrames = 0;
        if (Finished) return Impact;
        Frame++;
        if (_exchange < 0 || (_exchange + 1 < Beats.Length &&
            Frame >= Beats[_exchange+1] - TellAt(_exchange+1) - 1))
        {
            _exchange++;
            _stopped = _slipped = false;
            _hits = 0;
            _queued = BoxingKey.None;
        }
        if (key != BoxingKey.None)
        {
            var chosen = Prefer(Frame <= _expires ? _queued : BoxingKey.None, key);
            if (chosen == key) _expires = Frame + 4;
            _queued = chosen;
        }
        if (Frame <= _expires && Frame >= _locked)
            Act(_queued);
        TryWeave();

        // A committed blow wins a trade on its own contact tick. A successful
        // counter on an earlier tick never queues that incoming damage.
        if (ToBeat == 0 && !_stopped)
        {
            var safe = IsSweep ? _dodgeSide == 0 : _dodgeSide == -Side;
            if (safe && Frame - _dodge is >= 2 and <= 11)
            {
                _slipped = true;
                _broken = Frame;
                Land(BoxingImpact.Dodge, 1);
            }
            else
            {
                _cancelled = _lastStrike;
                _playerHit = Frame;
                _queued = BoxingKey.None;
                _locked = Frame + 18;
                Taken++;
                Land(BoxingImpact.Hurt, 2);
                return Impact;
            }
        }

        if (Frame - _lastStrike != Contact || _cancelled == _lastStrike)
            return Impact;
        if (_hand == Side && CanCounter)
        {
            _stopped = true;
            _broken = Frame;
            Land(BoxingImpact.Counter, 2);
        }
        else if (EvadeStart > EvadeCaught && Frame - EvadeStart <= 18)
        {
            // The committed lane is only clear after the initial push-off.
            // A punch to the destination, or one that catches the return, lands.
            if (Frame - EvadeStart is >= 3 and <= 14 && _hand != EvadeSide)
            {
                Land(BoxingImpact.Evaded, 0);
                return Impact;
            }
            EvadeCaught = Frame;
            Land(BoxingImpact.Clean, 1);
        }
        else if (Vulnerable)
            Land(BoxingImpact.Clean, 1);
        else
        {
            Land(BoxingImpact.Guard, 1);
            return Impact;
        }
        _hits++;
        Connected++;
        return Impact;
    }

    private void TryWeave()
    {
        // Leave the fast double jab uninterrupted. Use the two wider gaps
        // even if the strike was countered or the pilot never throws a punch.
        if ((_exchange != 0 && _exchange != Beats.Length - 2) ||
            ToBeat is > -18 or < -24 || EvadeStart >= Beats[_exchange]) return;
        bool incoming = _lastStrike != _cancelled && Frame - _lastStrike <= Contact;
        if (!incoming && ToBeat != -24) return;
        EvadeStart = Frame;
        EvadeSide = incoming ? -_hand : -Side;
        EvadeAttempts++;
    }

    private void Land(BoxingImpact impact, int pause)
    {
        Impact = LastImpact = impact;
        _lastContact = Frame;
        ImpactHand = _hand;
        ImpactSide = Side;
        PauseFrames = pause;
    }

    private void Act(BoxingKey key)
    {
        if (key == BoxingKey.None) return;
        if (key is BoxingKey.Left or BoxingKey.Right)
        {
            int hand = key == BoxingKey.Left ? -1 : 1;
            if (Frame - _lastStrike < (hand == _hand ? 14 : 9)
                || Frame - _dodge < (_slipped ? 5 : 10)) return;
            _lastStrike = Frame;
            _hand = hand;
            if (hand < 0) LeftStart = Frame;
            else RightStart = Frame;
        }
        else
        {
            if (Frame - _dodge < 15 || Frame - _lastStrike < 8) return;
            _dodgeSide = key == BoxingKey.Lean ? 0 : key == BoxingKey.SlipLeft ? -1 : 1;
            _dodge = Frame;
        }
        _queued = BoxingKey.None;
    }
}
