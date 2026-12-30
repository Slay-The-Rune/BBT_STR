namespace BBT_STR.Combat.Patterns;

[Flags]
internal enum BoxingKey : byte
{
    None = 0, Left = 1, Right = 2, SlipLeft = 4, SlipRight = 8, Lean = 16,
    HoldLeft = 32, HoldRight = 64, HoldDown = 128
}

internal enum PilotAction { Idle, Punch, Slip, Duck, Hurt }

// Distances use the controller's local coordinates. The renderer maps the
// same travel to the cockpit and arms, including a partially released slip.
internal struct BoxingPilot
{
    internal const int Contact = 3; // the press itself is tick one
    internal const int HurtTicks = 11;
    internal const int Protection = 18;
    internal PilotAction Action { get; private set; }
    internal int Age { get; private set; } = -1;
    internal int Hand { get; private set; }
    internal int Direction { get; private set; }
    internal int HurtAt { get; private set; } = -100;
    internal int DamageSide { get; private set; }
    internal bool Avoiding { get; private set; }
    internal float Travel { get; private set; }
    internal float Reach { get; private set; }
    internal BoxingImpact Result { get; private set; }
    internal bool AtContact => Action == PilotAction.Punch && Age == Contact;
    internal bool ContactNext => Action == PilotAction.Punch && Age == Contact - 1;
    internal float Slip => Action == PilotAction.Slip ? Direction * Travel / 64f : 0f;
    internal float Duck => Action == PilotAction.Duck ? Travel / 41f : 0f;
    private static readonly float DragY = 4 * 24 / MathF.Sqrt(24*24 + 8*8);
    private static readonly float ContactHeight = 24 * Contact - 6 * DragY;
    internal float Lift => Action == PilotAction.Punch ? Travel / ContactHeight : 0f;
    private float _velocity;
    private bool _return;
    private int _returnTicks;
    private int _left, _right, _slipLeft, _slipRight, _down;
    public BoxingPilot() { }

    internal void Step(int frame, BoxingKey keys, bool control)
    {
        // Independent edge lifetimes. Direction holds never retrigger actions.
        _left = Buffer(_left, keys, BoxingKey.Left, 2);
        _right = Buffer(_right, keys, BoxingKey.Right, 2);
        _slipLeft = Buffer(_slipLeft, keys, BoxingKey.SlipLeft, 3);
        _slipRight = Buffer(_slipRight, keys, BoxingKey.SlipRight, 3);
        _down = Buffer(_down, keys, BoxingKey.Lean, 3);
        bool defend = control && (_slipLeft > 0 || _slipRight > 0 || _down > 0);
        if (Action == PilotAction.Hurt && frame - HurtAt >= HurtTicks) ResetMotion();
        // Defense can cut the last part of the descent, once the cockpit
        // has returned to within 20 units of home.
        if (defend && Action == PilotAction.Punch && _return && Travel < 20) ResetMotion();
        if (control && Action == PilotAction.Idle)
        {
            if (defend)
            {
                Direction = _down > 0 ? 0 : _slipLeft > 0 ? -1 : 1;
                Action = Direction == 0 ? PilotAction.Duck : PilotAction.Slip;
                _velocity = Direction == 0 ? 10 : 36;
                _slipLeft = _slipRight = _down = 0;
            }
            else if (_left > 0 || _right > 0)
            {
                Hand = _left > 0 && (_right == 0 || Hand != -1) ? -1 : 1;
                _left = _right = 0;
                Action = PilotAction.Punch;
                _velocity = 24;
            }
        }

        if (Action == PilotAction.Idle) return;
        Age++;
        switch (Action)
        {
            case PilotAction.Punch: AdvancePunch(); break;
            case PilotAction.Slip:
                AdvanceEvasion((keys & (Direction < 0 ? BoxingKey.HoldLeft : BoxingKey.HoldRight)) != 0, false);
                break;
            case PilotAction.Duck: AdvanceEvasion((keys & BoxingKey.HoldDown) != 0, true); break;
        }
    }

    private static int Buffer(int previous, BoxingKey keys, BoxingKey bit, int ticks) =>
        (keys & bit) != 0 ? ticks : Math.Max(0, previous - 1);

    private void AdvancePunch()
    {
        if (Age < Contact)
        {
            // Upward speed 24 and lateral speed 8, slowing by 4 per tick.
            _velocity -= DragY;
            Travel += _velocity;
            Reach = Age switch { 0 => .08f, 1 => .33f, _ => .76f };
            return;
        }
        if (Age == Contact)
        {
            Reach = 1;
            return;
        }
        if (!_return)
        {
            int since = Age - Contact;
            if (Result == BoxingImpact.Evaded)
            {
                _velocity = _velocity * .81f - 1.2f;
                if (_velocity > 2)
                {
                    Travel += _velocity;
                    return;
                }
                _velocity = -6;
            }
            else if (since < (Result == BoxingImpact.Guard ? 11 : 5) - 1) return;
            _return = true;
        }
        _velocity -= 6;
        Travel = Math.Max(0, Travel + _velocity);
        Reach = Math.Min(Reach, Travel / ContactHeight * (Result == BoxingImpact.Guard ? .72f : 1f));
        if (Travel == 0) ResetMotion();
    }

    internal void Resolve(BoxingImpact impact)
    {
        Result = impact;
        if (impact != BoxingImpact.Evaded) _velocity = 0;
        else _velocity = _velocity * .81f - 1.2f;
        if (impact == BoxingImpact.Guard) Reach = .72f;
    }

    private void AdvanceEvasion(bool held, bool duck)
    {
        if (!_return)
        {
            _velocity *= duck ? .81f : .64f;
            _return = _velocity <= (duck ? (held ? .6f : 2f) : (held ? .4f : 10f));
            if (_return) Travel = MathF.Round(Travel);
        }
        if (_return)
        {
            _returnTicks++;
            _velocity -= duck || held ? 1f : 1.6f;
            if (Travel <= (duck ? 12f : 16f))
            {
                ResetMotion();
                return;
            }
        }
        Avoiding = duck ? _returnTicks < 3 : !_return && Age < 7;
        Travel = Math.Max(0, Travel + _velocity);
    }

    internal bool Clears(int side, bool sweep, int frame) =>
        frame - HurtAt < Protection || (Action == PilotAction.Duck && Avoiding) ||
        (!sweep && (Avoiding || Math.Abs(Slip * 247 - side * 64) > 164));

    internal void Hurt(int frame, int side)
    {
        ResetMotion();
        _left = _right = _slipLeft = _slipRight = _down = 0;
        HurtAt = frame;
        DamageSide = side;
        Action = PilotAction.Hurt;
        Age = 0;
    }

    private void ResetMotion()
    {
        Action = PilotAction.Idle;
        Age = -1;
        _velocity = Reach = Travel = 0;
        _return = Avoiding = false;
        _returnTicks = 0;
        Result = BoxingImpact.None;
        Direction = 0;
    }
}
