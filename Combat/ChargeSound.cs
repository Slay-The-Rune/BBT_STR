namespace BBT_STR.Combat;

/// <summary>Overlap the last 70 ms of the orange/yellow charge sample with its next pass.</summary>
internal sealed class ChargeSound
{
    private const float Crossfade = 0.07f;
    private readonly string _path;
    private readonly float _gain;
    private float _pitch;
    private float _position;
    private float _overlap;
    private StrAudio.Voice? _current;
    private StrAudio.Voice? _next;

    internal ChargeSound(string path, float gain, float pitch)
    {
        _path = path;
        _gain = gain;
        _pitch = pitch;
        // Hardware looping also covers frame stalls and pauses in the attack schedule.
        _current = StrAudio.Play(path, gain, pitch, loop: true);
    }

    internal void SetPitch(float pitch)
    {
        _pitch = Math.Max(0.01f, pitch);
        _current?.SetPitch(_pitch);
        _next?.SetPitch(_pitch);
    }

    internal void Tick(float delta)
    {
        if (_current is not { Alive: true })
            return;
        _position += Math.Max(0, delta) * _pitch;
        var length = (float)_current.Length;
        var window = Math.Min(length * 0.5f, Crossfade * _pitch);
        if (_next == null && _position >= length - window && _position < length)
        {
            _next = StrAudio.Play(_path, 0f, _pitch, loop: true);
            _overlap = _position;
        }

        if (_position >= length)
        {
            if (_next == null)
            {
                _position %= length;
                return;
            }
            _current.Stop();
            _current = _next;
            _next = null;
            _position -= _overlap;
            _current.SetGain(_gain);
        }
        else if (_next != null)
        {
            var blend = Math.Clamp((_position - _overlap) / Math.Max(length - _overlap, 0.001f), 0f, 1f);
            _current.SetGain(_gain * (1f - blend));
            _next.SetGain(_gain * blend);
        }
    }

    internal void Stop()
    {
        _current?.Stop(fade: true);
        _next?.Stop(fade: true);
        _current = _next = null;
    }
}
