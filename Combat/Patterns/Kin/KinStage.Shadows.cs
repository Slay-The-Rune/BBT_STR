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

    private readonly record struct Grip(Vector2 Pinch, float Twist, float Scale);

    private Grip GraspAt(KinHand hand, float frame)
    {
        var catchAt = hand.Grab;
        var release = hand.Release;
        var tug = Pulse(frame, catchAt + 2, 4);
        var wind = Ease(frame, release - 12, release - 5);
        var swing = Ease(frame, release - 5, release + 3);
        var recoil = Ease(frame, release + 3, release + 14);
        var load = Ease(frame, catchAt - 2, catchAt + 1) * (1 - swing);
        var emerge = 1 - Ease(frame, catchAt - 21, catchAt - 2);
        if (_score.Id == 92)
        {
            // The last throw comes over the top. Stop the spin in full view
            // above the crouching pair before the wrist whips to the right.
            var above = new Vector2(-46, -246) + new Vector2(158, -93) * emerge;
            var pinch = above + new Vector2(-52 * wind + 339 * swing + 85 * recoil,
                -21 * tug - 19 * wind + 62 * swing - 171 * recoil);
            return new Grip(pinch, 0.25f * emerge - 0.15f * tug - 0.33f * wind - 1.25f * swing,
                3.24f - 0.34f * emerge + 0.16f * load);
        }

        // Catch along the actual outgoing radius, then carry the stopped hook
        // outside the square to its new edge. Take the lane clear of the thrower.
        var start = Dir(hand.Outgoing.Side).Angle();
        var end = Dir(hand.Incoming.Side).Angle();
        var turn = Mathf.AngleDifference(start, end);
        if (Mathf.Abs(turn) > Mathf.Pi - 0.01f)
            turn = hand.Outgoing.Side == KinSide.Left ? Mathf.Pi : -Mathf.Pi;
        var arc = Ease(frame, catchAt + 4, release - 9);
        var axis = Vector2.FromAngle(start + turn * arc);
        var corner = 2 * axis.X * axis.Y;
        var high = Mathf.Max(-axis.Y, 0);
        var low = Mathf.Max(axis.Y, 0);
        var radius = 309 - 10 * axis.Y * axis.Y + 62 * corner * corner - 54 * high * high;
        radius += 88 * emerge + 22 * tug + (45 - 21 * high) * wind - (91 - 24 * high) * swing + 153 * recoil;
        // The lower rail sits just above the followers' health and intent icons.
        // Catch below the icons and keep the hook clear through the wind-up.
        radius += low * low * (54 - 19 * wind + 39 * swing);
        // Clear the hero's face on the left and the waiting dancer on the right.
        var offset = Vector2.Up * (99 * axis.X * axis.X * (1 - 0.79f * swing));
        var tilt = axis.Angle() - 0.36f * axis.X + 0.31f * wind - 0.49f * swing - 0.12f * tug;
        return new Grip(axis * radius + offset, tilt, 2.46f + 0.16f * load - 0.37f * emerge);
    }

    private void WindHand(KinHand hand)
    {
        var finale = _score.Id == 92;
        var form = Ease(_f, hand.Grab - 22, hand.Grab - 3) * (1 - Ease(_f, hand.Release + 1, hand.Release + 17));
        if (form <= 0) return;
        var pinch = Ease(_f, hand.Grab - 2, hand.Grab + 2) * (1 - Ease(_f, hand.Release - 1, hand.Release + 3));
        var grip = GraspAt(hand, _f);
        var scale = grip.Scale;
        var angle = -2.51f + grip.Twist;
        // The negative space between thumb and finger is the socket, not the
        // centre of the atlas cut. Rotate the whole costume around that socket.
        var c = grip.Pinch - (new Vector2(-35, 2) * scale).Rotated(grip.Twist);
        var dimensions = new Vector2(94, 98) * scale;
        var light = finale ? 1f : 0.72f;
        var gleam = Opacity(new Color(1.17f, 1.00f, 0.62f), 0.68f * form * light);
        var wrist = c + new Vector2(0, 37 * scale).Rotated(angle);

        Stamp(_back, Glow, c, dimensions * 1.88f, angle, Opacity(Flame, 0.60f * form * light));
        Stamp(_back, Sleeve, wrist + new Vector2(36, -38).Rotated(grip.Twist) * scale,
            new Vector2(-87, 122) * scale, 0.06f + grip.Twist,
            Opacity(new Color("304330"), form * (finale ? 0.87f : 0.46f)));
        for (var i = 1; i <= 4; ++i)
        {
            var offset = new Vector2(-2.5f, -1.35f) * i;
            Stamp(_back, Grasp, c + offset, dimensions, angle,
                Opacity(i == 1 ? Sun : Flame, (i == 1 ? 0.93f : 0.6f / i) * form * light));
        }
        Stamp(_back, Grasp, c, dimensions, angle, Opacity(finale
            ? new Color(0.49f + 0.22f * pinch, 0.74f + 0.13f * pinch, 0.83f)
            : new Color("346552"), form * (finale ? 1f : 0.91f)));

        var count = finale ? 164 : 112;
        var drift = 0.51f * (Mathf.Min(_f, hand.Grab) + Mathf.Max(0, _f - hand.Release));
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
    }

    // Exactly one hook is drawn on every frame, from the outgoing contact to
    // the inward flight. A failed block starts the rebound nearer the heart.
    private void TossHook(KinHand hand)
    {
        if (_f < hand.Outgoing.At || _f >= hand.Edge) return;
        var hit = _strikes.Find(s => s.Beat == hand.Outgoing);
        var start = Dir(hand.Outgoing.Side) * (hit.Blocked ? 61 : 21);
        var capture = GraspAt(hand, hand.Grab);
        var release = GraspAt(hand, hand.Release);
        var rim = Projectile(hand.Incoming, hand.Edge);
        // At the lower edge curve past the status icons on the way in and
        // out. Both ends stay pinned to the real hand and the shield lane.
        static Vector2 Bend(KinSide side, float t) => side == KinSide.Down
            ? Vector2.Right * (66 * Mathf.Sin(t * Mathf.Pi)) : Vector2.Zero;
        Vector2 Path(float frame)
        {
            if (frame <= hand.Grab)
            {
                var t = Ramp(frame, hand.Outgoing.At, hand.Grab);
                return Arc(start, capture.Pinch, 1 - (1 - t) * (1 - t), _score.Id == 92 ? 37 : 11)
                    + Bend(hand.Outgoing.Side, t);
            }
            if (frame < hand.Release) return GraspAt(hand, frame).Pinch;
            var back = Ramp(frame, hand.Release, hand.Edge);
            return Rim(release.Pinch, rim, back) + Bend(hand.Incoming.Side, back);
        }

        var caught = Ease(_f, hand.Outgoing.At + 1, hand.Grab);
        var away = Ramp(_f, hand.Release, hand.Edge);
        var held = caught * (1 - away);
        var jerk = Pulse(_f, hand.Grab, 3);
        var wind = Ease(_f, hand.Release - 12, hand.Release);
        var angle = GraspAt(hand, _f).Twist - 0.33f;
        var size = 49 + held * (_score.Id == 92 ? 57 : 45) + jerk * 11;
        var p = Path(_f);
        if (_f < hand.Grab)
            angle += (_f - hand.Grab) * 0.69f;
        else if (_f >= hand.Release)
        {
            var end = hand.Edge * 0.66f;
            var from = release.Twist - 0.33f;
            angle = from + away * (Mathf.Tau + Mathf.AngleDifference(from, end));
        }
        for (var i = 7; i > 0; i--)
        {
            var t = Mathf.Max(hand.Outgoing.At, _f - i * 0.54f);
            var q = Path(t);
            var next = Path(Mathf.Min(t + 0.54f, _f));
            if (q.DistanceSquaredTo(next) < 1) continue;
            Ray(_ink, q, next, 9 + 2 * (7 - i), Opacity(Straw, 0.082f * (8 - i)));
            Stamp(_ink, Hook, q, new Vector2(0.87f, 1) * size, angle - i * 0.17f,
                Opacity(Sun, 0.035f * (8 - i)));
        }

        // Warm rim light makes the metal legible against the dark fingers.
        var glow = held * (0.39f + 0.20f * wind);
        Stamp(_ink, Glow, p, Vector2.One * (size * 1.92f), 0, Opacity(Straw, glow));
        var stopped = Ease(_f, hand.Grab - 4, hand.Grab) * (1 - Ease(_f, hand.Release, hand.Release + 4));
        Stamp(_ink, Hook, p, new Vector2(0.87f, 1) * size, angle, Opacity(Sun, 1 - stopped));
        HeldHook(p, size, angle, Ice, stopped);
        var snap = jerk + Pulse(_f, hand.Release, 3);
        Stamp(_ink, Flash, p + Vector2.Up * 27, Vector2.One * 49, angle, Opacity(Ice, snap));
        var age = _f - hand.Release;
        if (age < 0) return;
        var v = (rim - release.Pinch).Normalized();
        for (var i = 0; i < 24; i++)
        {
            var ray = Vector2.FromAngle(i * 2.4f);
            var spray = release.Pinch + ray * (age * (3 + i % 9)) + v * (age * 9);
            Stamp(_ink, Hay, spray, new(5, 16), ray.Angle() + age * 0.47f, Opacity(Sun, 1 - away));
        }
    }
}
