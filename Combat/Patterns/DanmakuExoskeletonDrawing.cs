using Godot;
using Score = BBT_STR.Combat.Patterns.DanmakuExoskeletonScore;
using Move = BBT_STR.Combat.Patterns.DanmakuExoskeletonScore.Move;

namespace BBT_STR.Combat.Patterns;

internal static partial class DanmakuExoskeletonPattern
{
    private static readonly Color Rose = new("ff7499");
    private static readonly Color Silk = new("eb79ff");
    private static readonly Color Shell = new("ebb079");
    private static AtlasTexture? _body;
    private static AtlasTexture? _wing;

    private static void Paint(Node2D stage, Layout layout, Score score, float frame)
    {
        if (score.HasRig)
            DrawRig(stage, layout, score, frame);

        foreach (var b in score.Beats)
        {
            if (frame < b.Start || frame >= b.End) continue;
            var t = frame - b.Fire;
            var sling = b.Action == Move.Sling;
            var flipped = b.Mirror ? -1 : 1;
            var at = layout.Map(b.At(t));
            if (t < 0 || sling)
            {
                // A short dotted lead for the ricochet. No simulated guide can diverge from the hitbox.
                var start = Math.Max(0f, t);
                var end = sling ? Math.Min(start + 18, b.Active) : b.Active;
                var alpha = sling && t >= 0 ? .50f : .45f + .3f * Mathf.Abs(Mathf.Cos(t * .36f));
                for (var k = start; k < end; k += 1.15f)
                    stage.DrawCircle(layout.Map(b.At(k)), 2.2f, new Color(sling ? Silk : Rose, alpha), antialiased: true);
                if (t < 0)
                {
                    if (!sling)
                    {
                        var lip = layout.Map(new(b.Mirror ? 1f : 0f, b.Lane));
                        var tint = new Color(Rose, .65f);
                        // A solo runner may still be leaving the previous rail. Keep only the route cue then.
                        if (t >= -5f)
                            Roach(stage, lip + Vector2.Right * (flipped * -14f), flipped, frame, 0, false, tint);
                        var arrow = lip + Vector2.Right * (flipped * 19f);
                        stage.DrawPolyline([arrow + new Vector2(-7 * flipped, -6), arrow,
                            arrow + new Vector2(-7 * flipped, 6)], Rose, 3f, true);
                    }
                    continue;
                }
            }

            var phase = t / b.Active;
            if (sling)
            {
                for (var k = 1; k <= 4; k++)
                {
                    var p = layout.Map(b.At(t - k * 1.3f));
                    stage.DrawCircle(p, 12 - 2 * k, new Color(Silk, .55f - k * .1f), antialiased: true);
                }
                for (var impact = 12; impact <= 84; impact += 24)
                {
                    var distance = t - impact;
                    if (Math.Abs(distance) > 5f) continue;
                    var contact = layout.Map(b.At(impact));
                    var direction = impact % 48 == 12 ? 1f : -1f;
                    var deflect = direction * (1f - Math.Abs(distance) / 5f);
                    Bow(stage, contact, 38, 13f * deflect, Silk);
                    if (distance > 0)
                        stage.DrawArc(contact, 8 + distance * 3, 0, Mathf.Tau, 22,
                            new Color(Colors.White, 1f - distance / 5f), 1.6f, true);
                }
                Roach(stage, at, flipped, frame, t * .16f, false, Colors.White);
                continue;
            }

            var tilt = 0f;
            if (b.Action == Move.Drop)
            {
                tilt = Mathf.Pi * Smooth(phase, .23f, .40f) * (1 - Smooth(phase, .47f, .70f));
                if (phase is > .35f and < .55f)
                {
                    var grip = layout.Map(new(b.Mirror ? .55f : .45f, b.Lane));
                    stage.DrawLine(grip, at - new Vector2(6 * flipped, 3), Shell, 2.5f, true);
                }
                if (phase is >= .67f and < .86f)
                    Bow(stage, layout.Map(new(b.At(t).X, b.Destination)), 29,
                        Mathf.Sin((phase - .67f) / .19f * Mathf.Pi) * 7f, Silk);
            }
            if (b.Action == Move.Snag && phase is >= .34f and < .78f)
            {
                var grip = layout.Map(new(b.Mirror ? .55f : .45f, b.Lane));
                var pull = phase < .61f ? at.Y - grip.Y : 11f * Mathf.Sin((phase - .61f) * 36);
                Bow(stage, grip, 42, pull * .72f, Silk);
                if (phase < .61f)
                {
                    stage.DrawLine(grip + new Vector2(0, pull * .72f), at - new Vector2(10 * flipped, 2), Shell, 3, true);
                    tilt = -.25f + .12f * Mathf.Sin(t * 3);
                }
            }

            var flying = (b.Action is Move.Fly or Move.Snag) && phase is > .2f and < .86f;
            Roach(stage, at, flipped, frame, tilt, flying, Colors.White);
        }
    }

    private static float Smooth(float value, float start, float end)
    {
        var t = Math.Clamp((value - start) / (end - start), 0f, 1f);
        return t * t * (3 - 2 * t);
    }

    // Only the prop is persistent in the score. No second arena, input, collision or long-lived scene node.
    private static void DrawRig(Node2D stage, Layout layout, Score score, float frame)
    {
        var rest = layout.Map(new(.5f, -.99f));
        var rig = rest;
        var bend = 0f;
        var edge = stage.GetViewportRect().Size.X / Math.Max(.1f, stage.GetGlobalTransformWithCanvas().Scale.X) * .55f + 80f;
        if (frame < score.CarryFrames)
        {
            var full = score.CarryFrames == Score.FullCarry;
            if (full && frame < 19)
            {
                var runner = rest + new Vector2(Mathf.Lerp(-42, edge, Smooth(frame, 0, 19)), 28);
                Roach(stage, runner, 1, frame, 0f, false, Colors.White);
                return;
            }
            var coming = Smooth(frame, full ? 19 : 0, score.CarryFrames - 5);
            rig.X += edge * (1 - coming);
            rig.Y += Mathf.Sin(frame * 1.5f) * 3 * (1 - coming);
            var exit = Smooth(frame, score.CarryFrames - 5, score.CarryFrames);
            Roach(stage, rig + new Vector2(-exit * 94f, 29), -1, frame, -.09f, false, new Color(Colors.White, 1 - exit));
            if (exit > 0) bend = Mathf.Sin(exit * Mathf.Tau) * 6f;
        }

        var first = score.Beats[0];
        var launch = first.Action == Move.Sling;
        var faced = first.Mirror ? -1 : 1;
        if (launch && frame >= first.Start)
        {
            var pull = Smooth(frame, first.Start + 6, first.Fire);
            bend = frame < first.Fire
                ? (layout.Map(first.At(0)).Y - rest.Y) * pull
                : 12 * Mathf.Sin((frame - first.Fire) * .85f) * Math.Max(0, 1 - (frame - first.Fire) / 11);
        }

        var size = new Vector2(60f, 29f);
        var box = new Rect2(rig - size / 2f, size);
        stage.DrawRect(box, new Color("150d20"));
        stage.DrawRect(box, Colors.White, false, 3f);
        Bow(stage, rig, 28, bend, Silk);
        if (!launch || frame < first.Start || frame >= first.Fire) return;
        var walk = 1f - Smooth(frame, first.Start, first.Start + 7);
        var roach = rig + new Vector2(-faced * walk * 66, bend);
        Roach(stage, roach, faced, frame, (1 - walk) * Mathf.Pi, false, Colors.White);
    }

    private static void Bow(Node2D stage, Vector2 center, float span, float bend, Color color)
    {
        var mid = center + Vector2.Down * bend;
        stage.DrawPolyline([center - Vector2.Right * span, mid, center + Vector2.Right * span], color, 2, true);
    }

    private static void Roach(Node2D stage, Vector2 point, int facing, float frame, float tilt, bool flying, Color tint)
    {
        var scale = new Vector2(facing, 1);
        stage.DrawSetTransform(point, tilt * facing, scale);
        for (var side = -1; side <= 1; side += 2)
        {
            for (var leg = -1; leg <= 1; leg++)
            {
                var stride = Mathf.Sin(frame * 1.22f + leg * 2.1f + side) * 4f;
                stage.DrawPolyline([new(leg * 8, 0), new(leg * 10 + stride, side * 13),
                    new(leg * 10 + stride - 5, side * 16)], Shell * tint, 2, true);
            }
            var whisker = Mathf.Sin(frame * .59f + side) * 2;
            stage.DrawLine(new(13, side * 3), new(25, side * (10 + whisker)), Shell * tint, 1.5f, true);
        }
        stage.DrawSetTransform(point, tilt * facing + Mathf.Pi / 2, new Vector2(1, facing));
        var body = _body ??= Region(257, 55, 88, 148);
        stage.DrawTextureRect(body, new Rect2(-14, -20, 28, 40), false, tint);
        for (var side = -1; side <= 1; side += 2)
        {
            stage.DrawSetTransform(point, tilt * facing, scale);
            stage.DrawCircle(new(12, side * 5), 3f, new Color("fffad7") * tint, antialiased: true);
            if (!flying) continue;
            var spread = .66f + .34f * Mathf.Sin(frame * 2.6f);
            stage.DrawSetTransform(point, -side * spread * facing, scale);
            var wing = _wing ??= Region(425, 19, 69, 25);
            stage.DrawTextureRect(wing, new Rect2(-26, -5, 33, 11), false, tint);
        }
        stage.DrawSetTransform(Vector2.Zero);
    }

    private static AtlasTexture Region(int x, int y, int w, int h) => new()
    {
        Atlas = GD.Load<Texture2D>("res://animations/monsters/exoskeleton/exoskeleton.png"),
        Region = new Rect2(x, y, w, h), FilterClip = true
    };
}
