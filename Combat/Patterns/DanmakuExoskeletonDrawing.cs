using Godot;
using Score = BBT_STR.Combat.Patterns.DanmakuExoskeletonScore;
using Beat = BBT_STR.Combat.Patterns.DanmakuExoskeletonScore.Beat;
using Move = BBT_STR.Combat.Patterns.DanmakuExoskeletonScore.Move;
using Gait = BBT_STR.Combat.Patterns.DanmakuExoskeletonScore.Gait;

namespace BBT_STR.Combat.Patterns;

internal static partial class DanmakuExoskeletonPattern
{
    private const int PluckFrame = 44;
    private const float RigHalfWidth = 54, RigHalfHeight = 20;
    private static readonly Color Silk = new("eb79ff");
    private static readonly Color Aim = new("ffbc64");
    private static readonly Color Launch = new("8ef6ff");
    private static readonly Color Ink = new("1d0e28");

    private static void Paint(Node2D stage, Layout layout, Score score, float frame)
    {
        DrawSilk(stage, layout, score, frame);
        foreach (var beat in score.Beats)
        {
            if (frame < beat.Start || frame >= beat.End) continue;
            var t = frame - beat.Fire;
            if (beat.Action == Move.Sling)
                DrawLead(stage, layout, beat, t);
            else if (t < 0)
                DrawEntry(stage, layout, beat, t);
        }

        if (layout.Launcher is { } launcher) DrawRig(stage, launcher);
        foreach (var beat in score.Beats)
        {
            if (frame < beat.Fire || frame >= beat.End) continue;
            DrawEffects(stage, layout, beat, frame - beat.Fire);
        }
    }

    private static float Smooth(float value, float start, float end)
    {
        var t = Math.Clamp((value - start) / (end - start), 0f, 1f);
        return t * t * (3 - 2 * t);
    }

    private static void DrawEntry(Node2D stage, Layout layout, Beat b, float t)
    {
        var lip = layout.Map(new(b.Mirror ? 1 : 0, b.Lane));
        var dir = Vector2.Right * b.Facing;
        // Leave a clear gap around the SOUL. A returning run shows its actual turn point.
        var tint = new Color(Aim, .52f + .33f * Mathf.Abs(Mathf.Cos(t * .43f)));
        for (var i = 1; i < b.Active; i++)
        {
            if (b.RunStyle == Gait.Reverse && i > Beat.BrakeAt) break;
            var p = b.At(i);
            if (p.X is < .04f or > .96f) continue;
            stage.DrawCircle(layout.Map(p), 1.8f, tint, antialiased: true);
        }
        var arrow = lip + dir * (20 + 3 * Mathf.Sin(t * .65f));
        Chevron(stage, arrow, dir, Aim);
        Chevron(stage, arrow - dir * 10, dir, tint);
        if (b.RunStyle == Gait.Reverse)
        {
            var pivot = layout.Map(b.At(Beat.BrakeAt));
            var turn = b.Mirror ? Mathf.Pi : 0;
            stage.DrawArc(pivot + Vector2.Up * 7, 7, turn - Mathf.Pi / 2, turn + Mathf.Pi / 2, 12,
                Aim, 2.5f, true);
            Chevron(stage, pivot + Vector2.Up * 14 - dir * 8, -dir, Aim);
        }
        else if (b.Action != Move.Run)
        {
            var change = b.Action switch { Move.Drop => 18, Move.Fly => 14, _ => 18 };
            var heading = (layout.Map(b.At(change + 1)) - layout.Map(b.At(change - 1))).Normalized();
            Chevron(stage, layout.Map(b.At(change)), heading, tint);
        }
    }

    private static void Chevron(Node2D stage, Vector2 tip, Vector2 dir, Color color)
    {
        var side = dir.Orthogonal() * 6;
        Vector2[] mark = [tip - dir * 7 + side, tip, tip - dir * 7 - side];
        stage.DrawPolyline(mark, Ink, 6, true);
        stage.DrawPolyline(mark, color, 3, true);
    }

    private static void DrawLead(Node2D stage, Layout layout, Beat b, float t)
    {
        var now = Mathf.Max(t, 0);
        var end = Mathf.Min(now + Score.LeadFrames, b.Active);
        var strength = t < 0 ? .6f + .36f * Mathf.Cos(t * .5f) : .8f;
        // Time-spaced cyan beads speed up and slow down with the real flight.
        for (var k = now + .5f; k < end; k += .65f)
        {
            var fade = 1 - (k - now) / Score.LeadFrames;
            stage.DrawCircle(layout.Map(b.At(k)), 1.5f + fade, new Color(Launch, strength * (.35f + .65f * fade)), antialiased: true);
        }
        for (var hit = Score.FirstBounce; hit <= Score.LastBounce; hit += Score.BounceInterval)
        {
            var age = t - hit;
            if (age < -Score.LeadFrames || age > 7) continue;
            var pin = layout.Map(b.At(hit));
            if (age < 0)
            {
                var radius = 7 + -age * .65f;
                stage.DrawArc(pin, radius, 0, Mathf.Tau, 22, new Color(Launch, .67f), 2, true);
            }
            else
                Sparks(stage, pin, age / 7f, Launch);
        }
    }

    private static void Sparks(Node2D stage, Vector2 at, float age, Color color)
    {
        for (var i = 0; i < 6; i++)
        {
            var dir = Vector2.FromAngle(Mathf.Tau * (i + .5f) / 6);
            var tip = at + dir * (16 + age * 22);
            stage.DrawLine(tip - dir * (1 - age) * 11, tip, new Color(color, 1 - age), 3, true);
        }
    }

    private readonly record struct Pull(int Lane, float X, float Pixels);

    // Bend the strand itself. Multiple pulls can coexist on the same rail. The SOUL
    // still slides and swaps on the unbent centre lines, even while a foot is caught.
    private static void DrawSilk(Node2D stage, Layout layout, Score score, float frame)
    {
        Span<Pull> pulls = stackalloc Pull[score.Beats.Length];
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
            else if (b.Action == Move.Snag && t is >= Beat.Hook and < Beat.Escape + 10)
                pulls[count++] = new(b.Lane, b.GripX, HookBend(b, t));
            else if (b.Action == Move.Drop && t is >= Beat.Hang and < Beat.LetGo)
                pulls[count++] = new(b.Lane, b.GripX, 5 * Smooth(t, Beat.Hang, Beat.Hang + 2));
            else if (b.Action is Move.Drop or Move.Fly && t is >= Beat.Land and < Beat.Land + 10)
                pulls[count++] = new(b.Destination, b.At(Beat.Land).X, (b.Action == Move.Drop ? 11 : 5) * Recoil(t - Beat.Land));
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
                    if (pull.Lane != lane) continue;
                    // Shorter support on the wall side keeps both ends pinned.
                    var span = Mathf.Min(.21f, x < pull.X ? pull.X : 1 - pull.X);
                    var d = Mathf.Abs(x - pull.X) / span;
                    if (d < 1) offset += pull.Pixels * (1 - d) * (1 - d);
                }
                points[i] = layout.Map(new(x, lane)) + Vector2.Down * offset;
            }
            stage.DrawPolyline(points, new Color("710788"), 4, true);
            stage.DrawPolyline(points, new Color("d453ed"), 1.8f, true);
            stage.DrawCircle(points[0], 3, Silk);
            stage.DrawCircle(points[^1], 3, Silk);
        }
    }

    private static float HookBend(Beat b, float t) => t < Beat.Escape
        ? (b.At(t).Y - b.Lane) * 54 : -21.6f * Recoil(t - Beat.Escape);

    private static float Recoil(float age) => Mathf.Cos(age * .98f) * (1 - Smooth(age, 0, 10));

    private readonly record struct Prop(Vector2 Point, float Bend, bool Pluck = false);

    private static void DrawRig(Node2D stage, Prop prop)
    {
        var rig = prop.Point;
        var half = new Vector2(RigHalfWidth, RigHalfHeight);
        var box = new Rect2(rig - half, half * 2);
        stage.DrawRect(box, Ink);
        stage.DrawRect(box, Colors.White, false, 3);
        var middle = rig + Vector2.Down * prop.Bend;
        stage.DrawPolyline([rig - Vector2.Right * RigHalfWidth, middle, rig + Vector2.Right * RigHalfWidth], Silk, 2.6f, true);
        if (prop.Pluck) stage.DrawCircle(middle, 4, Colors.White);
    }

    private static void DrawEffects(Node2D stage, Layout layout, Beat b, float t)
    {
        var at = layout.Map(b.At(t));
        if (b.Action == Move.Run && b.RunStyle != Gait.Dash && t is >= Beat.BrakeAt and < Beat.Restart)
        {
            for (var i = 0; i < 3; i++)
            {
                var dust = at + new Vector2(-b.Facing * (17 + (t - Beat.BrakeAt) * (3 + i)), 5 + i * 3);
                stage.DrawLine(dust, dust + Vector2.Right * b.Facing * 6, Aim, 2, true);
            }
        }
        if (b.Action == Move.Snag && t is >= Beat.Escape and < Beat.Escape + 6)
            Sparks(stage, layout.Map(new(b.GripX, b.Lane)), (t - Beat.Escape) / 6, Silk);
        if (b.Action != Move.Sling) return;
        for (var k = 5; k >= 1; k--)
        {
            if (k > t * 2) continue;
            var p = layout.Map(b.At(t - k * .5f));
            stage.DrawCircle(p, 13 - k * 1.6f, new Color(Launch, .5f - .08f * k), antialiased: true);
        }
        stage.DrawArc(at, 31, 0, Mathf.Tau, 32, new Color(Launch, .85f), 2.2f, true);
    }
}
