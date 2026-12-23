namespace BBT_STR.Combat;

/// <summary>Shared clock for the return to normal speed and the one-step impact
/// stops. SOUL input, the field and pattern coroutines can visit in any order.</summary>
internal sealed class CyanHitstop
{
    internal const float Seconds = 1f / 30;
    internal const float ThawSeconds = 0.45f;
    private const double InitialRate = 0.12;
    private double _thawAge = ThawSeconds;
    private ulong _frame = ulong.MaxValue;
    private float _remaining;
    private float _scale = 1;
    internal float InputScale { get; private set; } = 1;
    internal bool Active => _remaining > 0 || InputScale != 1;
    internal bool NeedsSample => Active || _thawAge < ThawSeconds || _scale != 1;

    internal void Thaw(ulong frame)
    {
        _frame = frame;
        _scale = 0;
        _thawAge = 0;
    }

    // Integral of a smoothstep speed curve. Use real time for the independent
    // variable, so even the first step moves and a frame crossing the end keeps
    // its full-speed remainder.
    private static double WorldAge(double real)
    {
        var t = Math.Min(real, ThawSeconds);
        var u = t / ThawSeconds;
        return real - (1 - InitialRate) * t * (1 - u * u * (1 - u * 0.5));
    }

    internal void Strike(ulong frame)
    {
        // All impacts on this frame share one stop. Preserve its already sampled
        // delta so the burst, shards and counter appear before the pause begins.
        if (_frame != frame) _scale = InputScale = 1;
        _frame = frame;
        _remaining = Seconds;
    }

    internal float Sample(ulong frame, float dt, out float held)
    {
        held = 0;
        if (frame == _frame) return _scale;
        _frame = frame;
        if (dt <= 0) return _scale;
        var pause = Math.Min(dt, _remaining);
        _remaining -= pause;
        if (_remaining < 0.000001f) _remaining = 0;
        var available = dt - pause < 0.000001f ? 0 : dt - pause;
        // The player could already move during time stop. Only an actual
        // impact may interrupt the controls.
        InputScale = available / dt;
        var step = available;
        if (_thawAge < ThawSeconds)
        {
            var next = _thawAge + available;
            step = (float)(WorldAge(next) - WorldAge(_thawAge));
            _thawAge = next;
        }
        held = dt - step;
        return _scale = step / dt;
    }
}
