using Godot;

namespace BBT_STR.Combat.Patterns;

/// <summary>Positions are relative to the inside of the frame. The same lock is
/// used by the warning, the dying possibilities and the local contact tests.</summary>
internal readonly record struct KnowledgePalms(Vector2 Center, int Side, bool Edited)
{
    internal const float Beat = 60f / 132;
    internal const float Interval = Beat / 2;
    internal const float Radius = 24;
    internal float HalfWidth(int hand) => hand == 0 ? 24 : 20;
    internal Vector2 Gap(int hand) =>
        Center + Vector2.Right * (Side * (hand == 1 || hand == 2 && Edited ? -14 : 16));

    internal bool Touches(int hand, Vector2 soul, Vector2 halfSize)
    {
        var extents = (soul - Gap(hand)).Abs() + halfSize;
        return hand == 2 ? extents.LengthSquared() >= Radius * Radius : extents.X >= HalfWidth(hand);
    }

    // Only the left/right preference and a bounded offset influence gameplay.
    // The full-resolution history stays local. Never guess a remote trajectory
    // from interpolation, a monitor's refresh rate or local profile statistics.
    internal static KnowledgePalms Lock(Vector2 field, Vector2 past, Vector2 now,
        Vector2 direction, bool edited)
    {
        var middle = field / 2;
        var side = past.X < middle.X ? -1 : 1;
        var center = middle + new Vector2(
            Mathf.Clamp((now.X - middle.X) * .22f, -32, 32),
            Mathf.Clamp((now.Y - middle.Y) * .2f + direction.Y * 14, -34, 34));
        return new KnowledgePalms(center.Round(), side, edited);
    }

    internal float LeadIn(Vector2 size)
    {
        var far = ((Gap(0) - size / 2).Abs() + size / 2 - Vector2.One * 8).Abs();
        // Eight-way travel from the opposite corner, at slow speed plus reading time.
        var seconds = (Mathf.Max(far.X, far.Y) + .414214f * Mathf.Min(far.X, far.Y)) / 150;
        return Mathf.Ceil((seconds + .54f) / Beat) * Beat;
    }
}

internal static class KnowledgeStamp
{
    private const int Shift = 8, Edit = 1 << 19, Chain = 1 << 20;
    internal static int Encode(Vector2 past, Vector2 now, Vector2 direction, Vector2 mid, bool edited, bool full)
    {
        static int Pack(float v) => Math.Clamp(Mathf.RoundToInt(v / 2) + 128, 0, 255);
        return Pack(now.X - mid.X) | (Pack(now.Y - mid.Y) << Shift) |
            ((Math.Sign(direction.Y) + 1) << 16) | (past.X < mid.X ? 1 << 18 : 0) |
            (edited ? Edit : 0) | (full ? Chain : 0);
    }

    internal static bool Edited(int n) => (n & Edit) != 0;
    internal static bool Full(int n) => (n & Chain) != 0;
    internal static KnowledgePalms Decode(int n, Vector2 size, bool edited)
    {
        var mid = size / 2;
        var past = mid + ((n & 1 << 18) != 0 ? Vector2.Left : Vector2.Right);
        var now = mid + new Vector2((n & 255) - 128, ((n >> Shift) & 255) - 128) * 2;
        var direction = Vector2.Down * Math.Clamp(((n >> 16) & 3) - 1, -1, 1);
        return KnowledgePalms.Lock(size, past, now, direction, edited);
    }
}

internal sealed class KnowledgeReading
{
    internal const float Duration = .6f;
    internal const float Flood = 6f;
    internal const float Quiet = 10f;
    internal const float Picker = 14f;
    internal const float Reach = 50;
    internal int Side { get; private set; }
    internal int Last { get; private set; }
    internal float Progress { get; private set; }
    internal bool Accepted => Progress >= Duration - .00001f;

    internal void Tick(float dt, int inHeart, int approached)
    {
        if (Accepted) return;
        if (approached != 0) Last = approached;
        if (inHeart == 0 || Side != inHeart) Progress = 0;
        Side = inHeart;
        if (Side != 0) Progress = Mathf.Min(Duration, Progress + dt);
    }
}
