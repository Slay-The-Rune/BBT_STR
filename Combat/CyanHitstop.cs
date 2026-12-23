namespace BBT_STR.Combat;

/// <summary>Hold the newly drawn impact for one 30 Hz combat step. SOUL input,
/// projectile motion and pattern coroutines can visit a frame in any order.</summary>
internal sealed class CyanHitstop
{
    internal const float Seconds = 1f / 30;
    private ulong _frame = ulong.MaxValue;
    private float _remaining;
    private float _scale = 1;
    internal bool Active => _remaining > 0 || _scale != 1;

    internal void Strike(ulong frame)
    {
        // All impacts on this frame share one stop. Preserve its already sampled
        // delta so the burst, shards and counter appear before the pause begins.
        if (_frame != frame) _scale = 1;
        _frame = frame;
        _remaining = Seconds;
    }

    internal float Sample(ulong frame, float dt, out float held)
    {
        held = 0;
        if (frame == _frame) return _scale;
        _frame = frame;
        if (_remaining <= 0 || dt <= 0) return _scale = 1;
        held = Math.Min(dt, _remaining);
        _remaining -= held;
        // Keep the unspent fraction at refresh rates such as 75 and 144 Hz.
        if (_remaining < 0.000001f) _remaining = 0;
        _scale = dt - held < 0.000001f ? 0 : (dt - held) / dt;
        return _scale;
    }
}
