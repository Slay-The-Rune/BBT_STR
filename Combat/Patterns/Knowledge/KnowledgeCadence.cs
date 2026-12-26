namespace BBT_STR.Combat.Patterns;

// A positive jump on the armed FMOD timeline is the entry into the second
// layer. The earlier sound-start notification only allocates its voices.
internal sealed class KnowledgeCadence
{
    private const float Beat = 2 * KnowledgeRules.HalfBeat;
    // The common transient in the nine transitions follows their first samples.
    internal const float Attack = .032f;
    private const float ArmAhead = .554f + Attack;
    // The grip also switches the heart and pauses the tree. Submit that
    // drawing slightly before its presentation deadline.
    internal const float Grip = Beat - .012f;
    private float _anchor;
    private int _last;
    private bool _armed;
    internal bool Listening { get; private set; }
    internal bool Joined { get; private set; }
    internal float Time { get; private set; }

    internal KnowledgeCadence(int position)
    {
        Listening = position > 0;
        _last = position;
        var now = position * .001f;
        _anchor = MathF.Ceiling((now + 1.22f) / Beat) * Beat;
        Time = Listening ? now - _anchor - Attack : -1.40f;
    }

    // True exactly once per cast, including muted, paused and unclocked casts.
    internal bool Step(float dt, int position)
    {
        float next = Time + dt;
        if (Listening)
        {
            float now = position * .001f;
            bool jump = position - _last > 1000;
            if (jump && _armed && !Joined && Math.Abs(next) < .20f)
            {
                _anchor = MathF.Round(now / Beat) * Beat;
                Joined = true;
            }
            float sample = now - _anchor - Attack;
            // Keep reading through the three impacts. Polls are quantized by
            // the mixer, while rendering is quantized by the display.
            if (position <= 0 || Math.Abs(sample - next) > .145f) Listening = false;
            else
            {
                float error = sample + dt * .5f - next;
                float correction = jump ? error : error * .44f;
                next += Math.Clamp(correction, -dt * .70f, dt * .80f);
            }
            _last = position;
        }
        // A fraction of a millisecond on the integer FMOD clock must
        // not postpone contact by a whole frame after the hands meet.
        if (Time < 0 && Math.Abs(next) <= .001f) next = 0;
        if (Time < KnowledgeRules.HalfBeat && Math.Abs(next - KnowledgeRules.HalfBeat) <= .001f)
            next = KnowledgeRules.HalfBeat;
        Time = next;
        if (_armed || Time < -ArmAhead) return false;
        _armed = true;
        return true;
    }

    internal static float Squeeze(float since)
    {
        float t = Math.Clamp((since + .115f) / .115f, 0, 1);
        float release = Math.Clamp((since - .052f) / .101f, 0, 1);
        return (t * t * (3 - 2 * t)) * (1 - release * release * (3 - 2 * release));
    }

    internal static float MusicGain(float elapsed)
    {
        float t = Math.Clamp((elapsed - .135f) / .18f, 0, 1);
        return 1 - .48f * t * t * (3 - 2 * t);
    }
}
