using Godot;
using static BBT_STR.Combat.Patterns.KinArt;
using static BBT_STR.Combat.Patterns.KinMotion;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KinStage
{
    // Knuckles, tips and palm of the priest's open-hand attachment. Hay follows
    // that irregular contour. It never draws a generic ring around the hand.
    private static readonly Vector2[] Outline =
    [
        new(-47,-1), new(-36,-15), new(-30,-18), new(-32,-35),
        new(-23,-42), new(-6,-42), new(-2,-38), new(17,-49),
        new(29,-44), new(32,-38), new(24,-31), new(15,-25),
        new(20,0), new(25,2), new(22,-16), new(28,-22),
        new(36,-21), new(44,-7), new(46,9), new(34,23),
        new(14,43), new(2,48), new(-17,44), new(-39,28),
        new(-47,-1)
    ];

    private void WindHand()
    {
        var omen = _score.Id == 84;
        var finale = _score.Id == 92;
        if (finale && !Present(KinRole.A)) return;
        var form = omen ? Ease(_f, 141, 149) * (1 - Ease(_f, 161, 171))
            : finale ? Ease(_f, 63, 83) * (1 - Ease(_f, 98, 116))
            : Ease(_f, 46, 78) * (1 - Ease(_f, 123, 143));
        if (form <= 0) return;

        var pinch = finale ? Ease(_f, 76, 84) - Ease(_f, 94, 102)
            : Pulse(_f, omen ? 155 : 109, 10);
        var flick = finale ? Pulse(_f, 99, 7) : Pulse(_f, 117, 5) - Pulse(_f, 108, 6);
        var angle = -2.51f + 0.33f * (1 - form) - 0.24f * flick;
        var scale = (omen ? 1.37f : finale ? 3.49f : 2.29f) * (0.78f + form * 0.22f);
        var c = omen ? FlameTip + new Vector2(-155, -46)
            : finale ? HeldHook() - (new Vector2(-35, 5) * scale).Rotated(angle + 2.51f)
                + new Vector2(203, -132) * (1 - form) + new Vector2(38, -15) * flick
            : new Vector2(246 + 61 * flick, -246 + 47 * pinch - 40 * (1 - form));
        var dimensions = new Vector2(94, 98) * scale;
        var light = finale ? 1f : omen ? 0.4f : 0.54f;
        var highlight = new Color(1.17f, 1.00f, 0.62f);
        var gleam = Opacity(highlight, 0.68f * form * light);
        var wrist = c + new Vector2(0, 37 * scale).Rotated(angle);

        Stamp(_back, Glow, c, dimensions * 1.88f, angle, Opacity(Flame, 0.60f * form * light));
        Stamp(_back, Sleeve, wrist + new Vector2(36, -38) * scale, new Vector2(-87, 122) * scale, 0.06f,
            Opacity(new Color("304330"), form * (finale ? 0.87f : 0.26f)));
        for (var i = 1; i <= 4; ++i)
        {
            var offset = new Vector2(-2.5f, -1.35f) * i;
            Stamp(_back, Grasp, c + offset, dimensions, angle,
                Opacity(i == 1 ? Sun : Flame, (i == 1 ? 0.93f : 0.6f / i) * form * light));
        }
        Stamp(_back, Grasp, c, dimensions, angle, Opacity(finale
            ? new Color(0.49f + 0.22f * pinch, 0.74f + 0.13f * pinch, 0.83f)
            : new Color("142b25"), form * (finale ? 1f : 0.80f)));

        var count = finale ? 164 : omen ? 39 : 97;
        var drift = finale ? 0.51f * (Mathf.Min(_f, 83) + Mathf.Max(0, _f - 94)) : _f * 0.48f;
        for (var i = 0; i < count; ++i)
        {
            var v = Mathf.PosMod(i * 0.61803f + 0.009f * drift, 1) * (Outline.Length - 1);
            var segment = Math.Min(Outline.Length - 2, (int)v);
            var tail = Outline[segment];
            var tip = Outline[segment + 1];
            var knot = tail.Lerp(tip, v - segment);
            var fan = Mathf.PosMod(i * 0.31622f + 0.013f * drift, 1);
            var spread = (1 - form) * (180 + 59 * Mathf.Cos(i * 19.36f));
            var tangent = (tip - tail).Rotated(angle).Normalized();
            var p = c + (knot * scale).Rotated(angle);
            p += tangent.Orthogonal() * (4 + fan * fan * 24 + spread);
            p += tangent * (7 * Mathf.Cos(i * 1.62f + drift) - spread);
            var len = 11 + 12 * fan + (1 - form) * 26;
            var tint = i % 8 == 0 ? gleam : Opacity(i % 3 == 0 ? Sun : Bright, form * (1 - fan * 0.57f));
            Stamp(_back, i % 12 == 0 ? Leaf : Hay, p, i % 12 == 0 ? new(len * 1.7f, len * 0.52f) : new(7, len),
                tangent.Angle() + 0.32f * Mathf.Cos(i + drift) + (i % 12 == 0 ? 0 : Mathf.Pi / 2), tint);
        }
        if (!finale) return;
        if (_f is >= 85 and < 94)
        {
            var hook = HeldHook();
            var hold = Ease(_f, 85, 88);
            Stamp(_back, Glow, hook, new(138, 110), 0, Opacity(Straw, hold * 0.84f));
            Stamp(_back, Hook, hook, new(43, 50), -0.81f, Opacity(Sun, hold));
            Stamp(_back, Flash, hook + new Vector2(6, -12), Vector2.One * 33, 0.3f,
                Opacity(Ice, Pulse(_f, 88, 4)));
        }
        if (_f is > 94 and < 112)
        {
            var age = _f - 94;
            for (var i = 0; i < 38; ++i)
            {
                var ray = Vector2.FromAngle(i * 2.4f);
                var p = HeldHook() + ray * (age * (3 + i % 9)) + new Vector2(7 * age, 0.26f * age * age);
                Stamp(_back, Hay, p, new(5, 16), ray.Angle() + age * 0.47f, Opacity(Sun, 1 - age / 18));
            }
        }
    }

    private void HandTheatre(KinRig actor)
    {
        var t = Ease(_f, 9, 29) * (1 - Ease(_f, 147, 179));
        if (t <= 0) return;
        var talk = Pulse(_f, 93, 10);
        var tip = new Vector2(16, 0) * Pulse(_f, 132, 11);
        var lean = 0.22f * Pulse(_f, 134, 12);
        var origin = new Vector2(-17, -256 + 8 * Mathf.Sin(_f * 0.2f)) + tip;
        var wing = Mathf.Sin(_f * 0.24f) * 0.24f + 0.34f * talk;
        var shadow = Opacity(new Color("081610"), t);
        var rim = Opacity(Flame, 0.79f * t);
        var light = origin + new Vector2(0, -15);
        var back = new Vector2(613, 215) * (1 + 0.05f * Mathf.Sin(_f * 0.26f));
        Stamp(_back, Glow, light, back * 1.46f, 0, Opacity(Flame, 0.75f * t));
        Stamp(_back, Glow, light, back, 0, Opacity(LeafGold, 0.99f * t));
        Ray(_back, Eye, origin + new Vector2(113, -4), 29, Opacity(Flame, t * 0.57f));

        for (var side = -1; side <= 1; side += 2)
        {
            for (var j = 0; j < 9; ++j)
            {
                var bend = (j - 4) * 0.113f + wing;
                var length = 137 - 3 * j;
                var turn = lean - side * bend;
                var root = origin + new Vector2(side * (15 + j * 0.9f), -7 + j * 3);
                var p = root + new Vector2(side * length * 0.48f, 0).Rotated(turn);
                var size = new Vector2(side * length, 32 + j * 1.45f);
                Stamp(_back, Leaf, p + Vector2.Up * 2, size, turn, rim);
                Stamp(_back, Leaf, p, size, turn, shadow);
            }
        }

        Stamp(_back, Leaf, origin, new(155, 88), lean, shadow);
        actor.Draw(_back, actor.Current with { Center = origin, Scale = 0.233f, Tilt = lean }, shadow);
        var joint = origin + new Vector2(40, -9).Rotated(lean);
        var beak = joint + new Vector2(27, 1).Rotated(lean);
        var pitch = lean - 1.88f - talk * 0.26f;
        Stamp(_back, Mask, beak + Vector2.Up * 2, new(61, 101), pitch, rim);
        Stamp(_back, Mask, beak, new(61, 101), pitch, shadow);
        Stamp(_back, Leaf, beak + new Vector2(20, 12 + 8 * talk), new(80, 18), lean + 0.35f * talk, shadow);
        var eye = beak + new Vector2(-13, -7).Rotated(lean);
        Stamp(_back, Flash, eye, new(23, 23), 0.15f, Opacity(Flame, t));
        Stamp(_back, Core, eye, new(9, 11), 0, Opacity(Ice, t));
        if (_actors.TryGetValue(KinRole.B, out var b) && b.Showing)
        {
            var sneak = Ease(_f, 56, 87) * (1 - Ease(_f, 103, 126));
            if (sneak <= 0) return;
            var at = beak + new Vector2(121 - 80 * sneak, 76 - 65 * sneak);
            b.Draw(_back, b.Current with { Center = at, Scale = 0.11f, Tilt = sneak * 0.83f },
                Opacity(shadow, sneak * t));
        }
    }
}
