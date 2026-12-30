namespace BBT_STR.Combat.Patterns;

internal enum BoxingMove { Ready = 181, Fast, Heavy }
internal enum BoxingImpact { None, Guard, Clean, Counter, Dodge, Hurt, Evaded }
internal enum ConstructHand { Left = -1, Right = 1 }
internal enum BoxerState { Attack, Weave, Block, Stagger, Combo, Knockback, Exit, Feint }

// The two controllers advance once per 30 Hz tick. Only the selected pilot's
// input is replicated. Predictions run on a value copy, with no live side effects.
internal struct BoxingRound(BoxingMove move, BoxingPlan plan)
{
    internal BoxingRound(BoxingMove move, int handMask) : this(move, new BoxingPlan(handMask)) { }

    internal const int BaseDamage = 4;
    internal const float EntrySpeed = 1.33f * 1.20f;
    internal const int ActionHz = 30;
    internal const float EntryHz = EntrySpeed * ActionHz;
    internal const int RoundTicks = 270;
    internal const int MaxFrames = 512; // includes the final committed exchange and its recovery
    internal readonly BoxingMove Move = move;
    private int _start, _until, _impactAt = -100, _endRecovery;
    private bool _hitResolved, _weaved;
    private bool _strikePending, _readSpent;
    private int _chainGuard;
    internal BoxingReport Report;
    internal BoxingStyle Style => plan.Style;
    private BoxingKey _held;
    internal BoxingPilot Pilot = new();
    internal int Frame { get; private set; } = -1;
    internal int Exchange { get; private set; } = -1;
    internal int Connected { get; private set; }
    internal int Taken { get; private set; }
    internal int Combo { get; private set; }
    internal int EvadeAttempts { get; private set; }
    internal int EvadeStart { get; private set; } = -100;
    internal int EvadeSide { get; private set; }
    internal int EvadeCaught { get; private set; } = -100;
    internal int StoppedAt { get; private set; } = -100;
    internal BoxerState State { get; private set; }
    internal BoxingImpact LastImpact { get; private set; }
    internal int ImpactHand { get; private set; }
    internal int ImpactSide { get; private set; }
    internal int ContactAge => Frame - _impactAt;
    internal static int HitCount(BoxingMove kind) => kind == BoxingMove.Fast ? 4 : 3;
    private bool Last => Exchange == HitCount(Move) - 1;
    internal bool Finished => State == BoxerState.Exit && Pilot.Action == PilotAction.Idle || Frame + 1 >= MaxFrames;
    internal bool IsSweep => Move == BoxingMove.Heavy && Last;
    internal ConstructHand OpponentHand => plan.Side(Exchange) > 0
        ? ConstructHand.Left : ConstructHand.Right;
    internal int Side => -(int)OpponentHand;
    internal int GuardSide => State switch
    {
        BoxerState.Feint => plan.CoverSide,
        BoxerState.Combo when ContactAge >= 3 => _chainGuard,
        BoxerState.Weave when Frame - EvadeStart >= 15 => -EvadeSide,
        BoxerState.Block => ImpactHand,
        _ => 0
    };

    // One-based animation markers. The launch tick is also the first of
    // four forward steps. The last step activates a short-lived hit volume.
    private bool Quick => Move == BoxingMove.Fast || (Style == BoxingStyle.Pressure && Exchange == 0);
    private int Delay => Exchange == plan.DelayedPunch && Exchange >= 0 ? 11 : 0;
    internal int Flash => (IsSweep ? 15 : Quick ? 9 : 18) + Delay;
    internal int Launch => (IsSweep ? 23 : !Quick ? 20 : Exchange == 0 ? 15 : 12) + Delay;
    internal int AttackAge => Frame - _start;
    internal int ToBeat => Launch + 2 - AttackAge;
    private int ActiveTicks => IsSweep ? 2 : 3;
    internal bool Telegraph => State == BoxerState.Attack && ToBeat > 0;
    internal bool CanCounter => Telegraph && ToBeat > 3;
    internal bool Vulnerable => (State == BoxerState.Attack && ToBeat < 0) || State == BoxerState.Combo;
    internal bool MayHitNext => Pilot.ContactNext ||
        (State == BoxerState.Attack && !_hitResolved && ToBeat <= 1);
    internal bool IsDrive => State == BoxerState.Attack && ToBeat == 3;
    internal bool IsFlash => State == BoxerState.Attack && AttackAge + 1 == Flash;

    internal BoxingPilot NextPose()
    {
        var p = Pilot;
        p.Step(Frame + 1, _held, false);
        return p;
    }

    private void BeginAttack()
    {
        State = BoxerState.Attack;
        bool afterFeint = _strikePending;
        if (!afterFeint) Exchange++;
        _strikePending = false;
        _start = Frame;
        _hitResolved = _weaved = false;
        Combo = 0;
        _chainGuard = 0;
        // The extra windup affects neither the impact nor recovery duration.
        _endRecovery = _start + Launch + 2 + (IsSweep ? 23 : Launch - Delay + 2);
        if (!afterFeint && Exchange == plan.FeintPunch)
        {
            // A bait is not a damaging attack. Outcome or timeout both lead
            // into the reserved punch, preserving its network ordinal.
            _strikePending = true;
            Change(BoxerState.Feint, 14);
        }
    }

    private void Change(BoxerState state, int ticks)
    {
        State = state;
        _until = Frame + ticks;
    }

    private void AdvanceOpponent()
    {
        if (Exchange < 0) { BeginAttack(); return; }
        if (State == BoxerState.Exit || Frame < (State == BoxerState.Attack ? _endRecovery : _until)) return;
        if (_strikePending) { BeginAttack(); return; }
        // Only the long gaps contain a defensive movement. A block or a
        // caught slip spends that movement and invites the next attack.
        if (!_weaved && plan.WeaveAfter(Move, Exchange))
        {
            _weaved = true;
            Combo = 0;
            EvadeAttempts++;
            EvadeStart = Frame;
            EvadeSide = plan.CoverSide != 0 && (EvadeAttempts == 1 || Style == BoxingStyle.Cover)
                ? -plan.CoverSide : -Side;
            Change(BoxerState.Weave, Style == BoxingStyle.Pressure ? 18 : Move == BoxingMove.Fast ? 20 : 30);
        }
        else if (Last || (Frame >= RoundTicks && Exchange >= 2)) State = BoxerState.Exit;
        else BeginAttack();
    }

    internal BoxingImpact Step(BoxingKey keys)
    {
        if (Finished) return BoxingImpact.None;
        Frame++;
        AdvanceOpponent();
        _held = keys & (BoxingKey.HoldLeft | BoxingKey.HoldRight | BoxingKey.HoldDown);
        bool control = State != BoxerState.Exit && (Frame < RoundTicks || State == BoxerState.Attack);
        Pilot.Step(Frame, keys, control);
        if (State == BoxerState.Exit)
        {
            if (Pilot.AtContact) Pilot.Resolve(BoxingImpact.Evaded);
            return BoxingImpact.None;
        }

        if (State == BoxerState.Attack && !_hitResolved && ToBeat <= 0)
        {
            if (!Pilot.Clears(Side, IsSweep, Frame))
            {
                Pilot.Hurt(Frame, Side);
                _hitResolved = true;
                Taken++;
                if (Move != BoxingMove.Fast || Last) _endRecovery -= 10;
                return Land(BoxingImpact.Hurt);
            }
            if (-ToBeat + 1 >= ActiveTicks)
            {
                _hitResolved = true;
                return Land(BoxingImpact.Dodge);
            }
        }
        if (!Pilot.AtContact) return BoxingImpact.None;
        var result = ResolvePunch();
        Pilot.Resolve(result);
        return Land(result);
    }

    private BoxingImpact ResolvePunch()
    {
        if (State == BoxerState.Feint)
        {
            if (Pilot.Hand == GuardSide)
            {
                Change(BoxerState.Block, 6);
                return BoxingImpact.Guard;
            }
            Connected++;
            Change(BoxerState.Stagger, 9);
            return BoxingImpact.Clean;
        }
        if (CanCounter && Pilot.Hand == Side)
        {
            // Construct-specific intercept. It stops one windup; a full
            // three-punch opening instead rewards slipping the committed blow.
            StoppedAt = Frame;
            Change(BoxerState.Stagger, 9);
            Connected++;
            return BoxingImpact.Counter;
        }
        if (Vulnerable)
        {
            if (Pilot.Hand == GuardSide)
            {
                Combo = 0;
                Change(BoxerState.Block, 8);
                return BoxingImpact.Guard;
            }
            Connected++;
            Combo++;
            _chainGuard = 0;
            if (Combo == 1 && !_readSpent && plan.FollowPattern != 0)
            {
                // The first hit is already public. Commit to repeat or
                // switch now, before the next punch can possibly start.
                _chainGuard = Pilot.Hand * plan.FollowPattern;
                _readSpent = true;
            }
            if (Combo == 3) Change(BoxerState.Knockback, 17);
            else
            {
                // A heavy miss or the end of a rapid series leaves a longer
                // opening. The next hit consumes it and refreshes normal stun.
                int daze = Combo > 1 ? 0 : IsSweep ? 70 : Move == BoxingMove.Fast && Last ? 90 : 45;
                Change(BoxerState.Combo, 16 + (daze > 60 ? (daze - 16) / 2 : 0));
            }
            return BoxingImpact.Clean;
        }
        if (State == BoxerState.Weave)
        {
            int age = Frame - EvadeStart;
            if (age is >= 3 and <= 14 && Pilot.Hand != EvadeSide) return BoxingImpact.Evaded;
            EvadeCaught = Frame;
            if (age >= 15 && Pilot.Hand != EvadeSide)
            {
                Change(BoxerState.Block, 16);
                return BoxingImpact.Guard;
            }
            Change(BoxerState.Stagger, 9);
            Connected++;
            return BoxingImpact.Clean;
        }
        if (State is BoxerState.Stagger or BoxerState.Block)
        {
            Change(BoxerState.Block, 16);
            return BoxingImpact.Guard;
        }
        return BoxingImpact.Evaded;
    }

    private BoxingImpact Land(BoxingImpact result)
    {
        Report.Observe(result, Pilot.Hand, Side, Combo, Pilot.Direction, Pilot.Age, Exchange);
        LastImpact = result;
        _impactAt = Frame;
        ImpactHand = Pilot.Hand;
        ImpactSide = Side;
        return result;
    }

    // Hints describe an edge on the NEXT tick. Include the current hold,
    // the player's remaining motion and the entire enemy hit volume.
    internal BoxingImpact Predict(BoxingKey key, bool sustain = false)
    {
        var copy = this;
        var hold = !sustain ? _held : key switch
        {
            BoxingKey.SlipLeft => BoxingKey.HoldLeft,
            BoxingKey.SlipRight => BoxingKey.HoldRight,
            BoxingKey.Lean => BoxingKey.HoldDown,
            _ => _held
        };
        bool defending = key is BoxingKey.SlipLeft or BoxingKey.SlipRight or BoxingKey.Lean;
        bool started = false;
        for (int i = 0; i < (defending ? 14 : 6) && !copy.Finished; i++)
        {
            var result = copy.Step(hold | (i == 0 ? key : BoxingKey.None));
            if (copy.Exchange != Exchange || result == BoxingImpact.Hurt) break;
            if (copy.Pilot.Age == 0)
            {
                if (defending) started = copy.Pilot.Action is PilotAction.Slip or PilotAction.Duck;
                else started = copy.Pilot.Action == PilotAction.Punch && copy.Pilot.Hand == (key == BoxingKey.Left ? -1 : 1);
            }
            if (started && (defending ? result == BoxingImpact.Dodge : copy.Pilot.AtContact)) return result;
        }
        return BoxingImpact.None;
    }

    internal int Hints()
    {
        if (State == BoxerState.Exit) return 0;
        var left = Predict(BoxingKey.Left);
        var right = Predict(BoxingKey.Right);
        var evade = IsSweep ? BoxingKey.Lean : Side < 0 ? BoxingKey.SlipRight : BoxingKey.SlipLeft;
        int guard = 0;
        if (Pilot.Action == PilotAction.Punch && Pilot.Age < BoxingPilot.Contact)
        {
            var flight = this;
            for (int i = Pilot.Age; i < BoxingPilot.Contact && !flight.Finished; i++)
                if (flight.Step(_held) == BoxingImpact.Guard) guard = 32;
        }
        return guard | (left == BoxingImpact.Counter ? 1 : 0) | (right == BoxingImpact.Counter ? 2 : 0) |
            (left == BoxingImpact.Clean ? 4 : 0) | (right == BoxingImpact.Clean ? 8 : 0) |
            (Telegraph && ToBeat <= 12 && Predict(evade) == BoxingImpact.Dodge &&
                Predict(evade, true) == BoxingImpact.Dodge ? 16 : 0);
    }
}
