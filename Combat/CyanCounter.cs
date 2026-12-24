namespace BBT_STR.Combat;

/// <summary>The preview is immediate. During a confirmed cut each pearl gets a
/// separate accent, even on the same branch level. This clock has no gameplay effects.</summary>
internal sealed class CyanCounter(int spectrum = CyanChain.Spectrum)
{
    internal const float LayerSeconds = 0.07f;
    private const float HitSpacing = 0.042f;
    private CyanLink[] _path = [];
    private int _preview;
    private float _elapsed, _nextHit;
    internal int Value { get; private set; }
    internal float SinceHit { get; private set; } = 1;
    internal float SinceRainbow { get; private set; } = 1;
    internal bool IsPreview => _preview > 0;
    internal bool Rainbow => Value >= spectrum;

    internal void Confirm(CyanLink[] path)
    {
        _path = path;
        _elapsed = _nextHit = 0;
        _preview = Value = 0;
        SinceRainbow = 1;
        SetValue(1);
    }

    internal void Tick(float dt, int preview)
    {
        SinceHit += dt;
        SinceRainbow += dt;
        if (preview > 0 || _preview > 0)
        {
            _path = [];
            if (preview != _preview) SetValue(preview);
            _preview = preview;
            return;
        }

        _elapsed += dt;
        while (Value < _path.Length && _elapsed >= _nextHit)
            SetValue(Value + 1);
        if (Value == _path.Length && SinceHit >= 0.76f)
        {
            _path = [];
            Value = 0;
        }
    }

    private void SetValue(int value)
    {
        if (value >= spectrum && !Rainbow) SinceRainbow = 0;
        if (value < spectrum) SinceRainbow = 1;
        SinceHit = value > Value ? 0 : 1;
        Value = value;
        if (value < _path.Length)
            _nextHit = Math.Max(_nextHit + HitSpacing, _path[value].Level * LayerSeconds);
    }
}
