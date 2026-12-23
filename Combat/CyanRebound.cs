using Godot;

namespace BBT_STR.Combat;

/// <summary>One flight clock per accepted cut. Only the small impulse can
/// advance in stopped time. Both sides of a collision break on the same tick.</summary>
internal sealed class CyanRebound
{
    internal const float NudgeSeconds = 0.12f;
    internal const float ShardSeconds = 1.42f;
    internal CyanLink[] Path { get; }
    internal Vector2 Origin { get; }
    internal Vector2 Direction { get; }
    internal Vector2 Start => Path[0].Target.Center;
    internal Vector2 Destination { get; }
    internal Vector2 Position { get; private set; }
    internal float StrikeAge { get; private set; }
    internal float FlightAge => (float)_elapsed;
    internal float FlightSeconds => ImpactAt(0);
    internal int Broken { get; private set; }
    internal bool Released { get; private set; }
    internal float LastImpact => ImpactAt(Path.Length-1);
    internal float Life => LastImpact + ShardSeconds;
    private readonly Vector2 _nudge;
    private readonly float _travel;
    private double _elapsed;
    private Vector2 _releasePoint;

    internal CyanRebound(CyanLink[] path, Vector2 origin, Vector2 aim, Rect2 bounds)
    {
        Path = path;
        Origin = origin;
        Position = Start;
        Destination = path.Length > 1 ? path[1].Target.Center :
            (Start + aim*32).Clamp(bounds.Position,bounds.End);
        var delta = Destination-Start;
        var gap = delta.Length();
        Direction = gap > 0.001f ? delta/gap : aim;
        // Leave most of the gap open even for two nearly touching pearls.
        _nudge = Start + Direction * Mathf.Min(18, gap * (path.Length == 1 ? 0.5f : 0.25f));
        _travel = 0.12f + Mathf.Min(0.14f, gap/1250);
    }

    internal void WindUp(float dt)
    {
        if (Released) return;
        StrikeAge += dt;
        var left = 1 - Mathf.Min(1,StrikeAge/NudgeSeconds);
        Position = Start.Lerp(_nudge,1-left*left*left);
    }

    internal void Release()
    {
        if (Released) return;
        Released = true;
        _releasePoint = Position;
    }

    internal float ImpactAt(int index)
    {
        // Resolve both knives on the same 30 Hz grid. Two close hits must not
        // become two separate pauses just because one client draws more frames.
        var time = _travel + Math.Max(0, Path[index].Level - 1) * CyanCounter.LayerSeconds;
        return Mathf.Round(time / CyanHitstop.Seconds) * CyanHitstop.Seconds;
    }
    internal Vector2 ImpactPoint(int index) => index == 0 ? Destination : Path[index].Target.Center;

    internal void Advance(float dt)
    {
        if (!Released) return;
        // Avoid losing a beat to accumulated float error at exactly 30 Hz.
        _elapsed += dt;
        var u = Mathf.Clamp(FlightAge/FlightSeconds,0,1);
        Position = _releasePoint.Lerp(Destination, u * (0.32f + 0.68f * u));
        while (Broken < Path.Length && FlightAge >= ImpactAt(Broken)) Broken++;
    }
}
