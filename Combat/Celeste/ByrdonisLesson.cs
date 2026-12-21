namespace BBT_STR.Combat.Celeste;

internal enum ByrdonisCue { None, Jump, Dash, Grab, Climb, Cross, Spring }

/// <summary>Local hints in A.bin room A. Use the feet in room pixels, independent of camera and scale.</summary>
internal sealed class ByrdonisLesson(bool completed)
{
    private ByrdonisCue _previous;
    private float _elapsed;

    internal ByrdonisCue Update(float x, float feet, bool climbing, float dt, bool holdingGrab = false)
    {
        // The physics state briefly leaves Climb when mantling each step of the wall.
        var cue = At(x, feet, climbing || (holdingGrab && _previous == ByrdonisCue.Climb));
        if (cue != _previous)
        {
            // Taking hold of the wall must immediately reveal how to move up it.
            if (_previous != ByrdonisCue.Grab || cue != ByrdonisCue.Climb)
                _elapsed = 0;
            _previous = cue;
        }

        _elapsed += dt;
        return completed && _elapsed < 2.5f ? ByrdonisCue.None : cue;
    }

    private static ByrdonisCue At(float x, float feet, bool climbing)
    {
        if (feet <= 156 || feet > 316 || x < 0 || x >= 392)
            return ByrdonisCue.None;
        if (x < 78)
            return ByrdonisCue.Jump;
        if (x < 152)
            return feet > 266 || x < 109 ? ByrdonisCue.Dash : ByrdonisCue.None;
        if (x is >= 164 and < 216 && feet > 180)
            return climbing ? ByrdonisCue.Climb : ByrdonisCue.Grab;
        if (x is >= 336 and < 392 && feet > 259)
            return ByrdonisCue.Spring;
        if (x >= 285)
            return ByrdonisCue.Cross;
        return ByrdonisCue.None;
    }
}
