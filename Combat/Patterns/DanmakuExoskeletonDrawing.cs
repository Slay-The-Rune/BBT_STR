using Godot;
using Score = BBT_STR.Combat.Patterns.DanmakuExoskeletonScore;
using Beat = BBT_STR.Combat.Patterns.DanmakuExoskeletonScore.Beat;
using Move = BBT_STR.Combat.Patterns.DanmakuExoskeletonScore.Move;

namespace BBT_STR.Combat.Patterns;

internal static partial class DanmakuExoskeletonPattern
{
    private const float RigHalfWidth = 54, RigHalfHeight = 23;
    private static readonly Color Silk = new("eb79ff");

    private static void Paint(Node2D stage, Layout layout, Score score, float frame)
    {
        DrawSilk(stage, layout, score, frame);
        if (layout.Launcher is not { } prop) return;

        // Match the arena's filled border and inset, including the square corners.
        var half = new Vector2(RigHalfWidth, RigHalfHeight);
        var box = new Rect2(prop.Point - half, half * 2);
        stage.DrawRect(box, layout.Border);
        var inside = box.Grow(-layout.Thickness);
        stage.DrawRect(inside, DanmakuArena.FrameInteriorFill);
        var end = Vector2.Right * inside.Size.X * .5f;
        stage.DrawPolyline([prop.Point - end, prop.Point + prop.Pull, prop.Point + end], Silk, 2.6f, true);
    }

    private static float Smooth(float value, float start, float end)
    {
        var t = Math.Clamp((value - start) / (end - start), 0f, 1f);
        return t * t * (3 - 2 * t);
    }

    private readonly record struct Pull(int Lane, float X, float Pixels);

    // Bend the strand itself. Multiple pulls can coexist on the same rail. The SOUL
    // still slides and swaps on the unbent centre lines, even while a foot is caught.
    private static void DrawSilk(Node2D stage, Layout layout, Score score, float frame)
    {
        // A snag can leave its first rail vibrating while landing on the next.
        Span<Pull> pulls = stackalloc Pull[score.Beats.Length * 2];
        var count = 0;
        foreach (var b in score.Beats)
        {
            var t = frame - b.Fire;
            if (t < 0 || t > b.Active + 5) continue;
            if (b.Action == Move.Sling)
            {
                for (var hit = Score.FirstBounce; hit <= Score.LastBounce; hit += Score.BounceInterval)
                {
                    var dt = t - hit;
                    if (dt is < -2 or > 10) continue;
                    var p = b.At(hit);
                    var bend = dt < 0 ? Smooth(dt, -2, 0) : Recoil(dt);
                    pulls[count++] = new((int)p.Y, p.X, (p.Y == 2 ? 13 : -13) * bend);
                }
            }
            if (b.Action is not (Move.Drop or Move.Fly or Move.Snag)) continue;
            var local = t - b.Shift;
            if (b.Action == Move.Snag && local is >= Beat.Hook and < Beat.Escape + 10)
                pulls[count++] = new(b.Lane, b.GripX, HookBend(b, t));
            if (b.Action == Move.Drop && local is >= Beat.Catch and < Beat.LetGo + 10)
                pulls[count++] = new(b.Lane, b.GripX, HangBend(local));
            if (t >= b.Landing && t < b.Active)
            {
                var body = b.At(t);
                var bend = layout.Map(body).Y - layout.Map(new(body.X, b.Destination)).Y;
                pulls[count++] = new(b.Destination, body.X, bend);
            }
        }

        var points = layout.Strand;
        for (var lane = 0; lane < 3; lane++)
        {
            for (var i = 0; i < points.Length; i++)
            {
                var x = (float)i / (points.Length - 1);
                var offset = 0f;
                foreach (var pull in pulls[..count])
                {
                    if (pull.Lane != lane || pull.X is <= 0 or >= 1) continue;
                    // Shorter support on the wall side keeps both ends pinned.
                    var span = Mathf.Min(.21f, x < pull.X ? pull.X : 1 - pull.X);
                    var d = Mathf.Abs(x - pull.X) / span;
                    if (d < 1) offset += pull.Pixels * (1 - d) * (1 - d);
                }
                points[i] = layout.Map(new(x, lane)) + Vector2.Down * offset;
            }
            stage.DrawPolyline(points, new Color("710788"), 4, true);
            stage.DrawPolyline(points, new Color("d453ed"), 1.8f, true);
        }
    }

    private static float HangBend(float local) => 5 * (local < Beat.LetGo
        ? Smooth(local, Beat.Catch, Beat.Hang + 2) : Recoil(local - Beat.LetGo));

    private static float HookBend(Beat b, float t) => t - b.Shift < Beat.Escape
        ? (b.At(t).Y - b.Lane) * 54 : -21.6f * Recoil(t - b.Shift - Beat.Escape);

    private static float Recoil(float age) => Mathf.Cos(age * .98f) * (1 - Smooth(age, 0, 10));

    private readonly record struct Prop(Vector2 Point, Vector2 Pull = default);
}
