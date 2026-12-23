namespace BBT_STR.Combat;

/// <summary>One set of cues per stop. Physical impacts and the animated counter
/// have different clocks, especially when several branches break together.</summary>
internal sealed class CyanSoundCues(Action<string, float> play)
{
    private const string Cut = "cyan_cut.wav", ReturnCut = "cyan_return.wav",
        Intake = "cyan_draw.wav", Release = "cyan_thaw.wav", Finish = "cyan_finish.wav";
    private static readonly string[] Impacts =
    [
        "cyan_link.wav", "cyan_link2.wav", "cyan_link3.wav", "cyan_link4.wav",
        "cyan_link5.wav", "cyan_link6.wav", "cyan_link7.wav", "cyan_link8.wav",
    ];
    private static readonly string[] Accents =
    [
        "cyan_four.wav", "cyan_eight.wav", "cyan_twelve.wav", "cyan_sixteen.wav", "cyan_twenty.wav",
    ];
    internal static IEnumerable<string> Files => [Cut, ReturnCut, Intake, Release, Finish, .. Impacts, .. Accents];

    private int _cuts, _localCuts, _batch, _tier;
    private bool _intakePassed, _released, _finished;

    internal void Accept(bool local)
    {
        // A late network confirmation may need simulation catch-up, never a replay.
        if (_released) return;
        _cuts++;
        if (local)
            play(++_localCuts == 1 ? Cut : ReturnCut, 1);
        else
            play(Cut, 0.28f);
    }

    internal void Countdown(float remaining)
    {
        if (_intakePassed || _released || remaining > 0.20001f) return;
        _intakePassed = true;
        if (_cuts != 0 && remaining > 0) play(Intake, 1);
    }

    internal void Thaw()
    {
        if (_released) return;
        _released = true;
        if (_cuts != 0) play(Release, 1);
    }

    internal void Tick(bool impact, bool last, int count)
    {
        if (!_released) return;
        if (impact && !_finished)
        {
            // Both knives share a single hitstop and a single transient. Keep a
            // deep chain in the most distorted register without raising pitch.
            if (last)
            {
                _finished = true;
                play(Finish, 1);
            }
            else
            {
                if (_batch == Impacts.Length) _batch -= 3;
                play(Impacts[_batch++], 1);
            }
        }

        // Count-up can continue after the last collision. The same milestone
        // on both knives only needs one accent, even if the counters diverge.
        var tier = Math.Min(count / 4, Accents.Length);
        if (tier <= _tier) return;
        _tier = tier;
        play(Accents[tier - 1], last ? 0.65f : 1);
    }
}
