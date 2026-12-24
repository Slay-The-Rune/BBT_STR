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
    private float _lastLocal = float.PositiveInfinity, _lastRemote = float.PositiveInfinity;

    // Reliable confirmations can arrive together. Leave room for the overlapping
    // transients and the intake without muting any confirmed blade. The two
    // envelopes are independent so a remote burst cannot duck the local attack.
    private static float CutGain(ref float previous, float remaining, float quiet, float full)
    {
        var gap = previous - remaining;
        previous = remaining;
        var recovery = Math.Clamp((gap - 0.085f) / 0.080f, 0, 1);
        return quiet + (full - quiet) * recovery;
    }

    internal void Accept(bool local, float remaining)
    {
        // A late network confirmation may need simulation catch-up, never a replay.
        if (_released) return;
        _cuts++;
        if (local)
            play(++_localCuts == 1 ? Cut : ReturnCut, CutGain(ref _lastLocal, remaining, 0.67f, 1));
        else
            play(Cut, CutGain(ref _lastRemote, remaining, 0.035f, 0.28f));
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
