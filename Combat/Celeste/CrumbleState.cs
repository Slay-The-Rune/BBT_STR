using Godot;

namespace BBT_STR.Combat.Celeste;

// Each runner owns a temporary platform cycle. No elapsed time depends on
// the number of tiles, the visual animation or a remote player's last pose.
internal struct CrumbleState
{
    internal enum Stage { Ready, Stepped, Grabbed, Missing }
    internal Stage Phase { get; private set; }
    internal float Time { get; private set; }
    internal readonly bool Missing => Phase == Stage.Missing;
    internal readonly bool CheckingReturn(float dt) => Missing && Time + dt >= 2f - Epsilon;
    private const float Epsilon = 0.00001f;

    // At fractional scales, (x + width) * scale and x * scale + width * scale
    // can differ by a subpixel. Flush neighbors must not block a return.
    internal static Rect2 Interior(Rect2 box, float scale) => box.Grow(-0.0005f * scale);

    // Sample one map pixel above the platform and one pixel toward the
    // runner's gripping hand. Two adjacent platforms can both be touched.
    internal void Advance(float dt, Rect2 box, Rect2 body, float scale, int grip, bool obstructed)
    {
        if (Missing)
        {
            if (CheckingReturn(dt) && !obstructed && !Interior(box, scale).Intersects(body))
                this = default;
            else
                Time = Math.Min(2f, Time + dt);
            return;
        }

        var top = body.Size.X > 0 && body.End.Y <= box.Position.Y + 0.0005f * scale
            && box.Intersects(new Rect2(body.Position + Vector2.Down * scale, body.Size));
        if (Phase == Stage.Ready)
        {
            if (top) Phase = Stage.Stepped;
            else if (grip != 0 && body.Size.X > 0
                && box.Intersects(new Rect2(body.Position + Vector2.Right * (grip * scale), body.Size)))
                Phase = Stage.Grabbed;
            return;
        }

        Time += dt;
        // Leaving after the initial warning ends the extra standing allowance.
        // A side grab commits to the full cycle, even after letting go.
        float limit = Phase == Stage.Grabbed ? 1f : top ? 0.6f : 0.2f;
        if (Time + Epsilon < limit) return;
        Phase = Stage.Missing;
        Time = 0;
    }
}
