using Godot;
using static BBT_STR.Combat.Patterns.KinArt;
using static BBT_STR.Combat.Patterns.KinMotion;
using Pose = BBT_STR.Combat.Patterns.KinRig.Pose;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KinStage
{
    private bool Theatre => _score.Id == 87 && _score.Cast.A == KinMove.Dance && Present(KinRole.A)
        && _actors.ContainsKey(KinRole.A);

    private const int FeatherLead = 24;
    private static int LeaveBird(KinBeat beat) => beat.At
        - (beat.Group.Part == KinPart.Slash ? beat.Last ? 20 : 22 : FeatherLead);

    private readonly record struct Bird(Vector2 Center, float Lean, float Flap, float Open, float Tuck)
    {
        internal Vector2 Bill => Center + new Vector2(67 + 20 * Tuck, -8).Rotated(Lean);
        internal Vector2 Eye => Bill + new Vector2(-13, -7).Rotated(Lean);
        internal Vector2 Mouth => Bill + new Vector2(38, 6 + 4 * Open).Rotated(Lean);
        internal Vector2 Root(int wing, int j) => Center + new Vector2(wing * (15 + j * 0.9f), -7 + j * 3);
        internal float Angle(int wing, int j) => Lean - wing * ((j - 4) * 0.113f + Flap);
        internal float Length(int wing, int j) => (137 - 3 * j) * (wing > 0 ? 1 - 0.59f * Tuck : 1);
        internal Vector2 Tip(int wing, int j) => Root(wing, j)
            + new Vector2(wing * Length(wing, j) * 0.88f, 0).Rotated(Angle(wing, j));
    }

    // A cocks the wing on the arrival side, the light reaches the last
    // feather, and that same feather continues into the square. The bill
    // opens for B's three blades and finally spits B back out in person.
    private Bird BirdAt(float frame)
    {
        var flap = 0.18f * Mathf.Sin(frame * 0.21f);
        var tilt = 0f;
        var partner = _score.Cast.B == KinMove.Slash && Present(KinRole.B);
        var open = partner ? 1.34f * Pulse(frame, 72, 10) : 0;
        foreach (var beat in _score.Beats)
        {
            var age = frame - LeaveBird(beat);
            if (age is < -6 or > 5) continue;
            if (beat.Group.Part == KinPart.Slash)
            {
                if (!partner) continue;
                open += Pulse(age, 0, 5);
                tilt += 0.28f * Pulse(age, 1, 5);
            }
            else
            {
                var d = Dir(beat.Side);
                var beatWing = Pulse(age, -1, 4);
                tilt += 0.23f * d.X * beatWing;
                // Horizontal contacts light only one wing. Vertical contacts
                // always lift or lower both, including on a gold reversal.
                flap += d.Y == 0 ? 0.41f * Pulse(age, -3, 3) - 0.17f * Pulse(age, 1, 4)
                    : (d.Y < 0 ? 0.79f : -0.47f) * beatWing;
            }
        }
        var origin = new Vector2(-17 - 16 * open, -269 + 7 * Mathf.Sin(frame * 0.20f) - 18 * Mathf.Abs(flap));
        var tuck = partner ? Ease(frame, 60, 68) * (1 - Ease(frame, 109, 119)) : 0;
        return new Bird(origin, tilt, flap, open, tuck);
    }

    private static Vector2 BirdSource(Bird pose, KinBeat beat)
    {
        if (beat.Group.Part == KinPart.Slash) return pose.Mouth;
        return beat.Side switch
        {
            KinSide.Left => pose.Tip(-1, 3),
            KinSide.Right => pose.Tip(1, 3),
            // One feather under the breast, even when both wings signal.
            _ => pose.Center + new Vector2(0, 41)
        };
    }

    private float EnterBill => Ease(_f, 49, 75);
    private float LeaveBill => Ease(_f, 108, 118);

    private Pose Swallowed(Pose perch)
    {
        var bird = BirdAt(_f);
        var swallow = Ease(_f, 69, 76) * (1 - Ease(_f, 106, 111));
        var inside = new Pose(bird.Mouth + Vector2.Right * (27 - swallow * 47), 0.123f - 0.038f * swallow,
            -1.1f + 0.7f * swallow, Right: false, Clip: "attack_slash", Track: 1,
            Alpha: 1 - Ease(_f, 72, 77) + Ease(_f, 106, 110));
        return Travel(perch, inside, EnterBill, 81, Lane.Over);
    }

    private void HandTheatre(KinRig actor)
    {
        var t = Ease(_f, 0, 6) * (1 - Ease(_f, 148, 179));
        if (t <= 0) return;
        var bird = BirdAt(_f);
        var shadow = Opacity(new Color("081610"), t);
        var rim = Opacity(Flame, 0.79f * t);
        var light = bird.Center + new Vector2(0, -15);
        var back = new Vector2(613, 215) * (1 + 0.05f * Mathf.Sin(_f * 0.26f));
        Stamp(_back, Glow, light, back * 1.46f, 0, Opacity(Flame, 0.75f * t));
        Stamp(_back, Glow, light, back, 0, Opacity(LeafGold, 0.99f * t));
        Ray(_back, Eye, bird.Eye, 29, Opacity(Flame, t * 0.57f));

        for (var side = -1; side <= 1; side += 2)
        for (var j = 0; j < 9; ++j)
        {
            var length = bird.Length(side, j);
            var turn = bird.Angle(side, j);
            var root = bird.Root(side, j);
            var p = root + new Vector2(side * length * 0.48f, 0).Rotated(turn);
            // Rotate the left feather along its shaft so its tip stays on the lit edge.
            var size = new Vector2(length, 32 + j * 1.45f);
            if (side < 0) turn += Mathf.Pi;
            Stamp(_back, Leaf, p + Vector2.Up * 2, size, turn, rim);
            Stamp(_back, Leaf, p, size, turn, shadow);
        }
        Stamp(_back, Leaf, bird.Center, new(155, 88), bird.Lean, shadow);
        actor.Draw(_back, actor.Current with { Center = bird.Center, Scale = 0.233f, Tilt = bird.Lean }, shadow);
        var pitch = bird.Lean - 1.88f - bird.Open * 0.32f;
        Stamp(_back, Mask, bird.Bill + Vector2.Up * 2, new(61, 101), pitch, rim);
        Stamp(_back, Mask, bird.Bill, new(61, 101), pitch, shadow);
        Stamp(_back, Leaf, bird.Bill + new Vector2(20, 12 + 13 * bird.Open), new(80, 18),
            bird.Lean + 0.35f * bird.Open, shadow);
        Stamp(_back, Flash, bird.Eye, new(23, 23), 0.15f, Opacity(Flame, t));
        Stamp(_back, Core, bird.Eye, new(9, 11), 0, Opacity(Ice, t));
    }

    private void ProjectShots()
    {
        var bird = BirdAt(_f);
        foreach (var beat in _score.Beats)
        {
            if (!Present(beat.Group.Role)) continue;
            var depart = LeaveBird(beat);
            var age = _f - depart;
            if (age < -6 || _f >= beat.At - 14) continue;
            var slash = beat.Group.Part == KinPart.Slash;
            var live = !_spent.Contains(beat.Group);
            var light = !live ? Quiet : beat.Fold ? Straw : Flame;
            var tip = !live ? Quiet : beat.Fold ? Sun : Ice;
            var source = BirdSource(bird, beat);
            var charge = Pulse(age, -1, 5);
            var strength = live ? 1 : 0.55f;
            if (charge > 0)
            {
                var energy = Eye.Lerp(bird.Eye, Ramp(age, -6, -2));
                Stamp(_ink, Glow, energy, new(82, 54), 0, Opacity(light, charge));
                Stamp(_ink, Flash, energy, new(41, 36), _f * 0.13f, Opacity(tip, charge));
                if (!slash)
                {
                    var facing = Dir(beat.Side);
                    for (var side = -1; side <= 1; side += 2)
                    {
                        if (facing.X != 0 && side != facing.X) continue;
                        // Illuminate the outer contour rather than drawing a
                        // second projectile when both wings give the cue.
                        var j = facing.Y < 0 ? 7 : facing.Y > 0 ? 1 : 3;
                        var root = bird.Root(side, j);
                        var end = bird.Tip(side, j);
                        var feather = root.Lerp(end, Ease(age, -4, 0));
                        Ray(_ink, root, feather, 25, Opacity(light, charge * 0.64f));
                        Stamp(_ink, Leaf, root.Lerp(end, 0.56f),
                            new(bird.Length(side, j), 34), (end - root).Angle(), Opacity(tip, charge));
                        if (facing.Y == 0)
                            Stamp(_ink, Flash, feather, new(46, 46), 0, Opacity(tip, charge));
                    }
                    if (facing.Y != 0)
                        Stamp(_ink, Flash, source, new(43, 43), 0, Opacity(tip, charge));
                }
                Stamp(_ink, Glow, source, new(109, 86), 0, Opacity(light, charge * 0.88f));
            }
            if (age < 0 || beat.Last && slash) continue;

            var from = BirdSource(BirdAt(depart), beat);
            var t = Ramp(_f, depart, beat.At - 14);
            var p = Traverse(beat, from, depart, _f);
            var ahead = Traverse(beat, from, depart, _f + 0.2f);
            var angle = (ahead - p).Angle();
            var q = p;
            for (var k = 1; k <= 13; ++k)
            {
                var behind = Traverse(beat, from, depart, Mathf.Max(depart, _f - k * 0.48f));
                if (behind.DistanceSquaredTo(q) < 0.01f) break;
                Ray(_ink, behind, q, 36 - 2 * k, Opacity(light, strength * (0.84f - k * 0.061f)));
                if (k % 3 == 0)
                    Stamp(_ink, slash ? Slash : Leaf, behind, new(31, 14), (q - behind).Angle(),
                        Opacity(tip, strength * (0.48f - k * 0.033f)));
                q = behind;
            }
            if (slash) Stamp(_ink, Slash, p, new(49, 42), angle, Opacity(tip, strength));
            else
            {
                var size = Mathf.Lerp(83, 40, t);
                Stamp(_ink, Leaf, p, new(size, size * 0.41f), angle, Opacity(tip, strength));
                Stamp(_ink, Flash, p, Vector2.One * 37, _f * 0.17f, Opacity(tip, strength));
            }
        }
    }
}
