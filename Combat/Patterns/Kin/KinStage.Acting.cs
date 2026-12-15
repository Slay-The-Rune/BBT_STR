using Godot;
using static BBT_STR.Combat.Patterns.KinMotion;
using Pose = BBT_STR.Combat.Patterns.KinRig.Pose;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KinStage
{
    private static Pose Blend(Pose a, Pose b, float t, float height = 0)
    {
        var clip = t < 0.45f ? a : b;
        return new Pose(Arc(a.Center, b.Center, t, height), Mathf.Lerp(a.Scale, b.Scale, t),
            Mathf.LerpAngle(a.Tilt, b.Tilt, t), Mathf.Lerp(a.Squash, b.Squash, t),
            t < 0.35f ? a.Right : b.Right, clip.Clip, clip.Track,
            Mathf.Lerp(a.Raise, b.Raise, t), Mathf.Lerp(a.Look, b.Look, t),
            Mathf.Lerp(a.Light, b.Light, t), Mathf.Lerp(a.Alpha, b.Alpha, t),
            Mathf.Lerp(a.Stride, b.Stride, t), Mathf.Lerp(a.Lift, b.Lift, t),
            Mathf.Lerp(a.Palm, b.Palm, t), Mathf.Lerp(a.Reach, b.Reach, t),
            Mathf.Lerp(a.Support, b.Support, t));
    }

    private enum Lane { Auto, Over, Under }

    // Enter and leave on the outside of the square. The first throw used to
    // cross the player's reticle when the follower started on the far right.
    private static Pose Travel(Pose a, Pose b, float t, float jump, Lane lane = Lane.Auto)
    {
        if (t <= 0) return a;
        if (t >= 1) return b;
        var pose = Blend(a, b, t, jump);
        var d = b.Center - a.Center;
        if (d.LengthSquared() < 1) return pose;
        var projection = Mathf.Clamp(-a.Center.Dot(d) / d.LengthSquared(), 0, 1);
        var clearance = (a.Center + d * projection).Length();
        var bend = 1 - Ease(clearance, 130, 245);
        if (bend <= 0) return pose;
        var from = a.Center.Angle();
        var to = b.Center.Angle();
        // Resolve opposite sides consistently, even if the target is breathing.
        if (a.Center.X * b.Center.X < 0 && (lane != Lane.Auto || Mathf.Abs(d.X) > Mathf.Abs(d.Y)))
        {
            var above = lane == Lane.Over || lane == Lane.Auto && Mathf.Min(a.Center.Y, b.Center.Y) < -80;
            if (above && from > 0 && a.Center.X < 0) from -= Mathf.Tau;
            if (above && to > 0 && b.Center.X < 0) to -= Mathf.Tau;
            if (!above && from < 0 && a.Center.X < 0) from += Mathf.Tau;
            if (!above && to < 0 && b.Center.X < 0) to += Mathf.Tau;
        }
        else to = from + Mathf.AngleDifference(from, to);
        var radius = Mathf.Lerp(a.Center.Length(), b.Center.Length(), t);
        var arch = 4 * t * (1 - t);
        radius = Mathf.Lerp(radius, 282 + 0.12f * jump, arch);
        var outside = Vector2.FromAngle(Mathf.Lerp(from, to, t)) * radius;
        return pose with { Center = pose.Center.Lerp(outside, bend), Tilt = pose.Tilt + (to - from) * arch * 0.19f };
    }

    // Pose the joints first. The same transform used to draw the rig locates its
    // empty throwing palm, including skin, squash, flip and animated shoulder.
    private void Anchor(KinRole role, KinRig actor)
    {
        if (role == KinRole.Priest || !actor.Showing) return;
        var a = role == KinRole.A;
        void Touch(Vector2 point, float weight) => actor.PlaceBone("hand_back", point, weight);
        if (_shot == Shot.Palm && role == _palm)
            Touch(Dir(_command) * (_answered ? 64 : 74), Ease(_f, 6, 12) * (1 - Ease(_f, 24, 30)));
        if (_shot == Shot.Drawing && role != KinRole.C)
            Touch(PenPosition(a), Ease(_f, a ? 6 : 9, a ? 10 : 13) * (1 - Ease(_f, a ? 32 : 35, 40)));
        if (_shot == Shot.Folding && _score?.ReturnsShield == true)
        {
            // Carry the damaged rim down to the heart before releasing it.
            // The first shelter has just one dancer running under its left edge.
            if (_score.Id == 91 && role is KinRole.A or KinRole.B)
                Touch(FoldCenter + new Vector2((a ? 1 : -1) * (23 + 9 * FoldProgress), -7), 1 - Ease(_f, 9, 14));
            else if (_score.Id == 83 && role == KinRole.B)
                Touch(FoldCenter + new Vector2(-27, 6), Ease(_f, 0, 5) * (1 - Ease(_f, 9, 14)));
        }
        if (_shot != Shot.Play || role == KinRole.C || _score == null) return;
        if (_score.Id == 88 && Present(KinRole.B))
        {
            if (!a) Touch(HookPeg() + new Vector2(13, -2), Ease(_f, 86, 95) * (1 - Ease(_f, 108, 121)));
            if (_score.Intercepted)
            {
                var grasp = Ease(_f, a ? 171 : 169, a ? 175 : 177) * (1 - Ease(_f, 188, 195));
                // Stack the two wrists on the wooden grip, below the metal.
                Touch(CaughtHook() + (a ? new Vector2(-2, 5) : new Vector2(4, -4)), grasp);
            }
        }
        if (_score.Id == 92 && !a && _actors.TryGetValue(KinRole.A, out var other) && other.Showing)
            Touch(other.Current.Center + Vector2.Up * 43, Ease(_f, 79, 88)
                * (1 - Ease(_f, 108 + KinScore.FinaleHold, 119 + KinScore.FinaleHold)));
        // Pin the heels of the palms only during contact. The arms themselves
        // perform the lift and swing, so the bodies stay well apart.
        if (Clapping)
        {
            var age = _f - _score.Clap;
            var pad = actor.Current.Scale * 25;
            Touch(ClapPoint + Vector2.Right * (a ? -pad : pad),
                Ease(age, -2, 0) * (1 - Ease(age, 7, 10)));
        }
        if (_score.Id == 82 && a && _score.Slam >= 0 && Present(KinRole.B))
        {
            var grip = Ease(_f, 138, 142) * (1 - Ease(_f, 149, 152));
            Touch(HookPeg() + new Vector2(9 + 38 * Ease(_f, 142, 148), -12), grip);
        }
        if (_score.Id == 90 && role == KinRole.B && _score.Slam >= 0)
            Touch(new Vector2(65, 0), Pulse(_f, _score.Slam - 19, 6));
        if (_score.Id == 86)
        {
            var hold = Ease(_f, a ? 27 : 15, a ? 36 : 23)
                * (1 - Ease(RoadTime(_f), _plannedEnd - 27, _plannedEnd - 13));
            var x = Mathf.Lerp(a ? -145 : 160, 35, Alone) + 4 * Mathf.Sin(_f * 0.23f);
            Touch(new Vector2(x, 177), hold);
        }
        if (_score.Id == 91)
        {
            var hold = Ease(_f, a ? 111 : 57, a ? 140 : 76);
            var side = a ? 1 : -1;
            Touch(new Vector2(RoofX(_f) + 23 * side, -149 + side * SplitShield), hold);
        }
    }

    private Pose PoseActor(KinRole role, KinRig actor)
    {
        var home = actor.Home;
        if (_chase != null && _sources[role].StandIn)
            home = home with { Center = home.Center - new Vector2(_chase.Scroll, 0) - _arena.LayoutOffset };
        var start = _entrances[role];
        if (_shot == Shot.Folding)
        {
            var guide = _score?.ReturnsShield == true && (_score.Id == 91 && role is KinRole.A or KinRole.B
                || _score.Id == 83 && role == KinRole.B);
            if (guide)
            {
                var settle = 1 - Ease(_f, 0, 5);
                start = start with { Stride = start.Stride * settle, Lift = start.Lift * settle,
                    Squash = start.Squash * (1 - 0.11f * Pulse(_f, 9, 5)) };
            }
            return Travel(start, home, Ease(_f, guide ? 9 : 2, 24), role == KinRole.Priest ? 0 : 87);
        }

        if (_shot == Shot.Palm)
        {
            if (role != _palm) return Blend(start, home, Ease(_f, 0, 9));
            var at = Dir(_command) * 137;
            var hand = new Pose(at + Vector2.Down * (9 + (_answered ? Pulse(_f, 21, 9) * 8 : 0)), 0.168f,
                Right: _command == KinSide.Left, Clip: "attack_boomerang", Track: 14,
                Raise: Ease(_f, 5, 11) * 0.4f, Look: (_answered ? -8 : 8) * Ease(_f, 19, 26));
            return _f < 12 ? Travel(start, hand, Ease(_f, 0, 11), 29)
                : Travel(hand, home, Ease(_f, 25, 33), 45);
        }
        if (_shot == Shot.Drawing) return DrawPose(role, home);

        if (role == KinRole.Priest)
            return _score.IsPrelude ? home with { Look = 9 * Pulse(_f, 30, 17) } : PriestPose(home);
        var exitTime = Clapping || _score.Intercepted ? 17 : 12;
        var landing = _score.ReturnsShield ? 0 : Ease(_f, _score.End - exitTime, _score.End);
        // Let the thrower clear the path before A comes round the bottom.
        var wait = _score.Id == 88 && role == KinRole.A ? 17 : _score.Start;
        if (_score.IsPrelude != (role == KinRole.C))
            return Travel(start, home, Ease(_f, 0, 16), 30);

        var target = _score.ReturnsShield || (_score.RedIn && _score.IsPrelude)
            ? Shelter(role) : Duel(role);
        var inTime = _score.Id switch
        {
            81 => 16,
            // Land before following the player's call. Otherwise a late
            // horizontal input can change sides in the middle of the jump.
            84 when _score.Cast[role] == KinMove.Slash => 10,
            _ => _score.Cast[role] == KinMove.Throw ? 15 : 22
        };
        var entry = role != KinRole.A ? Lane.Auto : _score.Id switch
        {
            85 => Lane.Over,
            87 => Lane.Under,
            _ => Lane.Auto
        };
        var pose = Travel(start, target, Ease(_f, wait, wait + inTime), _score.Id == 81 ? 26 : 85, entry);
        var exit = _score.Id switch
        {
            84 when role == KinRole.B && _deflected && _command == KinSide.Left => Lane.Over,
            92 when role == KinRole.A => Lane.Under,
            _ => Lane.Auto
        };
        return Travel(pose, home, landing, _score.Id == 86 ? 38 : 70, exit);
    }

    private Pose DrawPose(KinRole role, Pose home)
    {
        if (role == KinRole.Priest || role == KinRole.C)
        {
            var throws = _windUp && role == KinRole.Priest && _f >= 29;
            return home with { Look = -6 * Pulse(_f, 26, 18), Clip = throws ? "attack_grenade" : home.Clip,
                Track = throws ? _f - 29 : home.Track };
        }
        var lead = role == KinRole.A;
        var s = lead ? 1f : -1f;
        var pen = PenPosition(lead);
        var position = pen + new Vector2(s * 63, -s * 12);
        if (_f > 35)
        {
            var t = Ramp(_f, 35, 45);
            position = new Vector2(lead ? 124 : -124, lead ? 49 : -49)
                .Lerp(new Vector2(lead ? -253 : 250, lead ? -192 : -139), t);
            position.Y -= (lead ? 105 : 192) * 4 * t * (1 - t);
        }
        var turn = new Pose(position, 0.144f, s * (0.18f * Mathf.Sin(_f * 0.48f)
            + Mathf.Tau * Ease(_f, 36, 45)), Right: _f < 41 ? !lead : lead,
            Clip: "attack_boomerang", Track: 14 + Ease(_f, 36, 45) * 14,
            Raise: lead ? Pulse(_f, 34, 9) : Pulse(_f, 42, 6));
        return Blend(home, turn, Ease(_f, 0, 12), 90);
    }

    private Vector2 PenPosition(bool a)
    {
        var v = Ramp(_f, a ? 10 : 13, a ? 32 : 35) * 2;
        return (a ? 1f : -1f) * (v < 1
            ? new Vector2(Mathf.Lerp(-61, 61, v), -61)
            : new Vector2(61, Mathf.Lerp(-61, 61, v - 1)));
    }

    private Pose PriestPose(Pose home)
    {
        var f = _f - _score.Start;
        var t = Ease(f, 0, 22) * (1 - Ease(_f, _score.End - 24, _score.End));
        var at = home.Center + new Vector2(-32 * t, -7 * Mathf.Sin(f * 0.12f) * t);
        var stance = home with { Center = at, Look = 6 * t };
        if (!Present(KinRole.A) && !Present(KinRole.B) && !Present(KinRole.C))
        {
            var left = Pulse(f, 7, 7);
            var right = Pulse(f, 17, 7);
            var twoSteps = Ease(f, 14, 24) * (1 - Ease(_f, _score.End - 22, _score.End));
            var step = (f - 18) * 0.37f;
            stance = stance with
            {
                Center = at + new Vector2(-116 * twoSteps, twoSteps * 11 * Mathf.Cos(step * 2)),
                Look = 18 * (left - right), Tilt = 0.12f * (right - left) + 0.08f * Mathf.Sin(step) * twoSteps,
                Stride = 73 * Mathf.Sin(step) * twoSteps, Lift = 44 * Mathf.Cos(step) * twoSteps
            };
        }
        if (_score.Cast.Priest == KinMove.Ritual)
        {
            var salute = _score.Id == 92 ? Pulse(_f, 99, 23) : Pulse(_f, 120, 40);
            return stance with { Clip = "rally", Track = Mathf.Clamp(f, 0, 23) + 31 * Ease(_f, _score.End - 32, _score.End),
                Tilt = -0.14f * salute, Look = 17 * salute };
        }
        if (_score.Cast.Priest == KinMove.Beam)
        {
            var fire = _score.Shades.Count > 0 ? _score.Shades[0].Start
                : Theatre ? LeaveBird(_score.Beats[0]) : 28;
            var track = 12 * Ease(_f, Math.Max(0, fire - 15), fire) + 21 * Ramp(_f, fire, _score.End - 25)
                + 21 * Ease(_f, _score.End - 25, _score.End);
            return stance with { Clip = "attack_laser", Track = track, Light = Pulse(_f, fire, 5) * 0.42f };
        }

        var first = _score.Beats.FindIndex(b => b.Group.Role == KinRole.Priest);
        if (first < 0) return stance;
        var release = _score.Beats[first].At - Lead(_score.Beats[first].Group.Part);
        var ahead = _f - release;
        if (ahead is < -16 or > 38) return stance with { Tilt = -0.06f * Pulse(_f, _score.End - 35, 20) };
        var windUp = ahead < 0 ? 16 * Ramp(_f, Mathf.Max(0, release - 16), release) : 16 + ahead;
        return stance with { Clip = "attack_grenade", Track = windUp, Light = Pulse(windUp, 15, 4) * 0.35f };
    }

    private Pose Duel(KinRole role)
    {
        var left = role == KinRole.A;
        var t = _f + (left ? 4 : 0);
        var rest = new Pose(new Vector2(left ? -255 : 255, 62 + 7 * Mathf.Sin(t * 0.31f)), 0.163f,
            Right: left, Track: t);
        if (_score.Id == 86) return Carry(role, rest);
        if (_score.Id == 92 && _f > 57)
        {
            var enter = left ? ThrowPose(role, rest) : rest with { Clip = "buff", Track = t * 1.06f };
            return left ? Blend(enter, Finale(role, rest), Ease(_f, 57, 77), 18) : Finale(role, rest);
        }

        var action = _score.Cast[role];
        if (action == KinMove.Slash) return SlashPose(role, rest);
        if (_score.Id == 88 && role == KinRole.B && _f > 67)
        {
            var point = new Pose(new Vector2(270, -117 + 11 * Mathf.Sin(t * 0.2f)), 0.153f,
                Clip: "attack_boomerang", Track: 14, Raise: Pulse(_f, 96, 17), Look: -9);
            if (_score.Intercepted)
            {
                var brake = Ease(_f, 164, 175);
                var lean = Pulse(_f, 177, 7);
                var step = (_f - 164) * 0.88f;
                var run = brake * (1 - Ease(_f, 175, 181));
                point = point with { Center = point.Center.Lerp(CaughtHook() + new Vector2(71, 18), brake),
                    Tilt = -0.21f * lean, Squash = 1 - 0.19f * lean, Stride = 87 * run * Mathf.Sin(step),
                    Lift = 55 * run * Mathf.Cos(step), Look = -9 + 19 * lean };
            }
            return Travel(ThrowPose(role, rest), point, Ease(_f, 67, 94), 43, Lane.Over);
        }
        if (action == KinMove.Throw)
        {
            if (_score.Id == 82 && _f > 60)
            {
                var strain = Pulse(_f, 90, 19) + Pulse(_f, 132, 17);
                var pull = rest with { Center = new Vector2(-266 - 19 * strain, -135 + 25 * strain),
                    Clip = "attack_boomerang", Track = 15 + 16 * Ease(_f, 191, 225),
                    Right = true, Tilt = -0.24f * strain, Squash = 1 - 0.13f * strain };
                return Blend(ThrowPose(role, rest), pull, Ease(_f, 60, 80), 42);
            }
            return ThrowPose(role, rest);
        }

        var dancer = rest with { Clip = "buff", Track = t * 1.06f,
            Look = Mathf.Sin(t * 0.18f) * 6, Center = rest.Center + Vector2.Up * 15 * Pulse(t % 28, 14, 12) };
        if (_score.Id == 81 && _f > 98 && Present(KinRole.B))
        {
            // Repeat the open-palm invitation in the fourth turn. This
            // time its partner has already kicked away from the left edge.
            var wait = Ease(_f, 98, 148);
            var scratch = Pulse(_f, 171, 9);
            var glance = Ease(_f, 153, 163);
            var spot = new Vector2(-362, 81 - 122 * wait + 9 * scratch);
            var offer = new Pose(spot, 0.197f, 0.23f * scratch, 1 - 0.08f * glance,
                true, "attack_boomerang", 14 + 3 * scratch, Raise: 1.9f * scratch,
                Palm: Ease(_f, 135, 148) * (1 - Ease(_f, 160, 168)),
                Look: 14 * glance - 22 * scratch, Stride: (1 - wait) * 65 * Mathf.Sin(t * 0.52f),
                Lift: (1 - wait) * 43 * Mathf.Cos(t * 0.52f));
            return Blend(dancer, offer, Ease(_f, 98, 123), 21);
        }
        if (_score.Id == 84)
        {
            dancer = dancer with { Center = new Vector2(-327, 123 + 11 * Mathf.Sin(t * 0.35f)) };
            if (_command == KinSide.Left && Present(KinRole.B))
            {
                if (Clapping) return HighFive(true, _f - _score.Clap, false);
                var offer = HighFive(true, _f - 177, false);
                var fail = Ease(_f, 157, 167);
                offer = offer with { Palm = offer.Palm * (1 - fail), Reach = 0, Look = offer.Look + 18 * fail };
                return Blend(dancer, offer, Ease(_f, 129, 153), 31);
            }
            var join = Ease(_f, 132, 156);
            var ready = new Pose(new Vector2(-375, -54), 0.158f, Right: true, Clip: "attack_boomerang",
                Track: 15, Raise: join, Look: 6);
            return Blend(dancer, ready, join);
        }
        if (_score.Id == 87)
            return dancer with { Center = new Vector2(-273, -95), Raise = 0.6f + 0.35f * Mathf.Sin(t * 0.39f) };
        if (_score.Id == 89)
        {
            // A can go round any half of the rim. Let the wind push B out
            // of the way, then hold its dance halfway as the hand appears.
            var stare = Ease(t, 94, 119);
            var gust = Pulse(t, 43, 30) + Pulse(t, 105, 21);
            return dancer with { Center = new Vector2(394 + 27 * gust, 49 + dancer.Center.Y - 24 * stare),
                Track = Mathf.Min(t, 95), Tilt = -0.15f * gust, Look = 22 * stare };
        }
        return dancer;
    }

    private Pose ThrowPose(KinRole role, Pose rest)
    {
        var first = _score.Beats.Find(b => b.Group.Role == role && b.Group.Part == KinPart.Out);
        var last = _score.Beats.FindLast(b => b.Group.Role == role && b.Group.Part == KinPart.Back);
        if (first == default) return rest;
        var release = first.At - Lead(KinPart.Out);
        var track = Mathf.Clamp(7 + _f - release, 0, 9)
            + 10 * Mathf.Abs(Mathf.Sin(Mathf.Max(0, _f - release - 2) * 0.032f));
        if (last != default) track += 18 * Ease(_f, last.At, last.At + 14);
        var axis = Dir(first.Side);
        var at = axis * 258 + axis.Orthogonal() * (_score.Id == 85 ? 124 : 58);
        // The throw travels across the frame outside the playable space.
        var aim = new Pose(at, rest.Scale, Right: at.X < 0, Clip: "attack_boomerang", Track: track);
        if (last != default)
        {
            var back = Dir(last.Side);
            var catcher = back * 248 + back.Orthogonal() * 57;
            if (_score.Id == 85) catcher = new Vector2(-261, -112);
            var tween = Ease(_f, first.At + 8, last.At - 13);
            if (_score.Id == 66 && _score.ChooseAt >= 0) tween = Ease(_f, _score.ChooseAt, last.At - 13);
            // Avoid crossing the heart when the return is on the opposite side.
            var end = aim with { Center = catcher, Right = catcher.X < 0 };
            aim = Travel(aim, end, tween, 46);
            if (_score.Id == 85 && Present(KinRole.A))
            {
                // Swing behind the real dancer instead of through its body.
                var arc = Mathf.Sin(tween * Mathf.Pi);
                aim = aim with { Center = aim.Center + Vector2.Left * (127 * arc), Tilt = -0.26f * arc };
            }
        }
        return aim;
    }

    private Pose SlashPose(KinRole role, Pose rest)
    {
        var last = _score.Beats.FindLast(b => b.Group.Role == role && b.Group.Part == KinPart.Slash);
        if (last == default) return rest;
        var face = last.Side;
        if (_score.Id is 84 or 88 && _f < _score.ChooseAt) face = _command;
        var axis = Dir(face);
        var delta = _f - last.At;
        var side = face == KinSide.Left;
        var ledge = axis * 242;
        var t = _f;
        var sway = Mathf.Sin((t + (role == KinRole.A ? 3 : 0)) * 0.25f);
        var foot = ledge + new Vector2(0, 4 * sway);
        var start = rest with { Center = foot, Right = side, Look = 8 * sway };
        if (_score.Id == 81 && _f < 162 && Present(KinRole.A))
        {
            // Plant a foot just above A. The third blade comes from above
            // and the fourth from that foot, before B vaults over the box.
            var tap = Pulse(t, 100, 6) + Pulse(t, 110, 6) + Pulse(t, 120, 6) + Pulse(t, 132, 6);
            var bend = Pulse(t, 150, 7);
            var turn = Ease(t, 151, 162);
            var hang = new Pose(new Vector2(-225 + 20 * tap, -116 + 59 * Ease(t, 122, 148)),
                0.154f, -0.14f * tap - 0.31f * bend, 1 - 0.1f * tap - 0.2f * bend, true,
                "attack_boomerang", 13 + 3 * tap, Raise: 0.29f * tap, Look: -11 * bend,
                Stride: 92 * tap, Lift: 47 * tap);
            start = Travel(start, hang, Ease(t, 74, 98), 82, Lane.Over);
            start = Travel(start, rest with { Center = ledge, Right = side }, turn, 95, Lane.Over);
            start = start with { Tilt = start.Tilt + Mathf.Tau * turn };
        }
        if (_score.Id == 84 && _f < 138)
        {
            var walk = Ease(t, 62, 87) - Ease(t, 106, 137);
            var call = _f < 55 ? Vector2.FromAngle((-1 + _calledSide) * Mathf.Pi / 2) : axis;
            var perimeter = call.Rotated((side ? -1 : 1) * walk * Mathf.Pi) * 251;
            start = start with { Center = perimeter, Right = perimeter.X < 0,
                Tilt = sway * 0.26f, Clip = "buff", Track = _f * 1.6f };
            if (_f < 47)
            {
                var follow = DanmakuGreenSoulGameplay.IntendedFacing;
                var nod = follow.Y * (1 - Ease(_f, 31, 47));
                start = start with { Center = perimeter + Vector2.Down * 49 * nod, Look = 13 * nod };
            }
        }
        if (_score.Id == 85 && _f < last.At - 10)
        {
            var beat = Pulse(t, 47, 7) + Pulse(t, 74, 7) + Pulse(t, 112, 7);
            var stomp = Pulse(delta, -18, 6);
            start = start with { Center = foot + new Vector2(0, 11 * stomp - 8 * beat),
                Clip = "buff", Track = t, Look = sway * 9, Raise = 0.78f * beat,
                Squash = 1 - 0.21f * stomp, Stride = 93 * stomp, Lift = 51 * Pulse(delta, -21, 4) };
        }
        if (_score.Id == 87)
        {
            start = start with { Center = foot + Vector2.Up * (43 + 42 * Mathf.Abs(sway)), Raise = 0.85f };
            if (Theatre) start = Swallowed(start);
        }
        if (_score.Id == 88)
        {
            var v = Ease(t, 87, 111);
            var sideArc = Vector2.FromAngle((-1 + _calledSide) * Mathf.Pi / 2);
            start = Blend(rest, start, v) with
            {
                // The thrower is pointing above the notch. Come in from below.
                Center = Vector2.FromAngle(Mathf.Pi - Mathf.Pi * (1 + _calledSide) * 0.5f * v) * 250
                    + Vector2.Down * ((1 - v) * (1 - v) * (rest.Center.Y + 118)
                        + v * 66 * (1 - Ease(t, 115, 135))),
                Right = v < 0.5f || sideArc.X < 0,
            };
        }
        if (_score.Id == 82 && _score.Slam >= 0 && Present(KinRole.B) && _f is > 128 and < 155)
        {
            var tug = Ease(_f, 141, 149);
            var reach = new Pose(HookPeg() + new Vector2(74 + 43 * tug, -41 - 9 * tug),
                0.16f, 0.13f - 0.38f * tug, 1 - 0.2f * tug, false, "attack_boomerang", 14,
                Raise: -0.42f, Look: -8 * tug);
            var jump = Ease(_f, 128, 142);
            start = Travel(start, reach, jump * (1 - Ease(_f, 149, 155)), 116);
        }
        if (_score.Id == 90 && delta is > -29 and < -10)
        {
            var touch = Pulse(delta, -19, 9);
            start = start with { Center = ledge - axis * (117 * touch),
                Clip = "attack_boomerang", Track = 14, Raise = touch * 0.31f };
        }

        var coil = Pulse(delta, -7, 6);
        var flash = Pulse(delta, -9, 3.5f);
        if (delta < 0)
        {
            var rush = Ramp(delta, -6, 0);
            var runUp = ledge + axis * (21 * coil);
            var launch = runUp.Lerp(axis * 112, rush * rush);
            var attack = new Pose(launch, 0.161f, (side ? 1 : -1) * (Mathf.Tau * rush - 0.15f * coil),
                1 - 0.26f * coil + 0.07f * Mathf.Sin(rush * Mathf.Pi), side,
                "attack_slash", 6 * Ramp(delta, -10, 0), Light: flash * 0.92f);
            if (Theatre) return Travel(start, attack, LeaveBill, 43, Lane.Over);
            var sling = (_score.Id == 81 && Present(KinRole.A)) || (_score.Id == 82 && Present(KinRole.B));
            return Blend(start, attack, sling ? Ease(delta, -9, -6) : Ease(delta, -16, -10));
        }

        var sign = side ? 1 : -1;
        var highFive = _score.Id == 84 && role == KinRole.B && side && Present(KinRole.A);
        var catchIt = _score.Intercepted || highFive;
        var distance = _deflected ? (catchIt ? 95 : 158) : -373;
        var length = _deflected ? 12 : 15;
        var after = Ramp(delta, 0, length);
        var push = axis * (112 + distance * after);
        var fall = 4 * after * (after - 1) * 75 + after * (catchIt ? -25 : 85);
        var position = push + Vector2.Down * fall;
        var spin = sign * Mathf.Tau * Ease(delta, 0, length);
        var bounce = new Pose(position, 0.158f, spin, 1 - 0.24f * Pulse(delta, 0, 3),
            side, "attack_slash", 6 + 18 * after, Light: 0.56f * Pulse(delta, 0, 3));
        if (highFive && Clapping)
            return Blend(bounce, HighFive(false, _f - _score.Clap, false), Ease(delta, 3, 12), 24);
        if (_score.Intercepted)
        {
            var skid = Pulse(_f, 177, 8);
            var catchPose = new Pose(CaughtHook() + new Vector2(-62, 21), 0.158f,
                0.22f * skid, 1 - 0.22f * skid, true, "attack_boomerang", 14, Raise: 0.2f, Look: -11 * skid,
                Stride: 56 * skid);
            return Blend(bounce, catchPose, Ease(delta, 6, 11));
        }
        if (delta < length) return bounce;
        if (_score.Slam == last.At)
        {
            // Land on the side the impact actually sent us to. A straight
            // trip back to the other side would cross the now mobile SOUL.
            var onLeft = push.X < 0;
            var down = _score.Id == 90 ? Pulse(delta, 25, 11) : Pulse(delta, 58, 12);
            var spot = new Pose(new Vector2(onLeft ? -268 : 268, 47 + down * 31), 0.16f,
                -0.18f * down, 1 - 0.18f * down, onLeft, "attack_boomerang", 14,
                Raise: -0.58f * down, Look: 9 * down);
            return Blend(bounce, spot, Ease(delta, length, length + 12), 20);
        }
        return Travel(bounce, rest, Ease(delta, length, length + 19), 48);
    }

    private Pose Carry(KinRole role, Pose rest)
    {
        var f = RoadTime(_f);
        var x = Mathf.Lerp(role == KinRole.A ? -196 : 115, -14, Alone);
        var step = _f * 0.66f + (role == KinRole.A ? 1 : 0);
        var brake = Ease(f, role == KinRole.A ? 145 : 135, role == KinRole.A ? 156 : 146);
        var trip = Pulse(f, 155, 10);
        var pos = new Vector2(x + brake * 13, 219 + 5 * Mathf.Sin(step) - trip * 9);
        var weight = Ease(_f, role == KinRole.A ? 29 : 16, role == KinRole.A ? 36 : 24)
            * (1 - Ease(f, _plannedEnd - 25, _plannedEnd - 13));
        var carry = new Pose(pos, 0.174f + 0.026f * weight, 0.13f * Mathf.Sin(step) * (1 - brake) - 0.46f * trip,
            1 - 0.089f * Mathf.Cos(step) - 0.14f * Pulse(_f, 32, 5) - 0.07f * Alone, true, "attack_boomerang", 14,
            Raise: 2.1f + 0.15f * Mathf.Cos(step), Stride: 104 * Mathf.Sin(step) * (1 - brake) + 77 * trip,
            Lift: 65 * Mathf.Cos(step) * (1 - brake), Support: weight);
        if (role == KinRole.A)
        {
            var duck = Pulse(_f, 26, 6);
            var run = Travel(ThrowPose(role, rest), carry, Ease(_f, 16, 36), 20);
            return run with { Center = run.Center + Vector2.Down * (59 * duck),
                Squash = run.Squash * (1 - 0.22f * duck) };
        }
        return carry;
    }

    private Pose Finale(KinRole role, Pose rest)
    {
        var a = role == KinRole.A;
        var late = a ? 0 : -4;
        var f = _f - KinScore.FinaleHold * Ease(_f, 95, 111 + KinScore.FinaleHold);
        var duck = Ease(_f, 78 + late, 95 + late) * (1 - Ease(f, 111, 129));
        var wait = rest with { Center = new Vector2(a ? -258 : 248, 47 + duck * 29),
            Clip = a ? "attack_boomerang" : "buff", Track = a ? 15 + 3 * Mathf.Sin(_f * 0.62f) : _f,
            Squash = 1 - duck * 0.19f, Look = 12 * duck, Tilt = 0.17f * duck };
        if (!a && Present(KinRole.A) && f is > 58 and < 144)
        {
            var shield = new Pose(new Vector2(-334, -43 + 18 * duck), 0.17f,
                Tilt: 0.21f, Right: true, Clip: "attack_boomerang", Track: 15, Raise: -0.14f);
            // Crouch under the frame on the way in. The giant hand has
            // dispersed by the return, so go over the top, clear of the next cut.
            var approach = Ease(_f, 58, 85) * (1 - Ease(f, 112, 144));
            var shelter = Travel(wait, shield, approach, 36, f >= 112 ? Lane.Over : Lane.Under);
            var low = Ease(shelter.Center.Y, 133, 214);
            var step = _f * 0.91f;
            return shelter with
            {
                Center = new Vector2(shelter.Center.X - 63 * Pulse(_f, 79, 6),
                    Mathf.Lerp(shelter.Center.Y, 202 + 4 * Mathf.Sin(step), low)),
                Squash = shelter.Squash * (1 - 0.23f * low), Scale = shelter.Scale * (1 - 0.23f * low),
                Tilt = shelter.Tilt * (1 - 0.81f * low), Stride = low * 94 * Mathf.Sin(step),
                Lift = low * 52 * Mathf.Cos(step)
            };
        }
        if (!Present(KinRole.A) || !Present(KinRole.B))
        {
            // A reaches for its own returning hook. B notices the empty side.
            var call = Ease(f, 139, 170);
            if (!a) return wait with { Look = wait.Look - 17 * call, Squash = 1 - 0.13f * call };
            var catchOwn = new Pose(new Vector2(-63, -243), 0.17f, Right: true,
                Clip: "attack_boomerang", Track: 15 + 17 * Ease(f, 177, 190), Raise: 0.21f * call);
            return Travel(wait, catchOwn, call, 88);
        }
        var age = _f - _score.Clap;
        return Travel(wait, HighFive(a, age, true), Ease(age, a ? -52 : -49, a ? -28 : -20), 84);
    }

    private Pose Shelter(KinRole role)
    {
        var late = _score.Id == 91;
        if (role == KinRole.C || (!late && role == KinRole.A))
        {
            var y = 0f;
            var attack = 0f;
            foreach (var sweep in _score.Sweeps)
            {
                if (sweep.Group.Role != role || _f < sweep.Start - 20) continue;
                var move = Ease(_f, sweep.Start - 20, sweep.Start - 6);
                y = Mathf.Lerp(y, sweep.Below ? -83 : 83, move);
                attack = Mathf.Max(attack, Pulse(_f, sweep.Start - 3, 12));
            }
            var slash = _score.Cast[role] == KinMove.Slash;
            var track = slash ? Mathf.Clamp(_f - 35, 0, 23)
                : role == KinRole.C ? 16 * Ease(_f, 19, 37) + 21 * Ease(_f, 71, 93)
                : 16 * Ease(_f, 39, 63) + 21 * Ease(_f, 148, 174);
            return new Pose(new Vector2(-271 + attack * 32, y), 0.155f, -0.18f * attack, Right: true,
                Clip: slash ? "attack_slash" : "attack_boomerang", Track: track);
        }
        var lag = late ? 0 : 6 - 12 * Ease(_f, 148, 172);
        var x = RoofX(_f - lag);
        var step = _f * 0.69f + (role == KinRole.A ? 1 : 0);
        if (late)
        {
            var a = role == KinRole.A;
            var reach = Ease(_f, 110, 141);
            var offset = (a ? 1 : -1) * 53;
            var height = a ? -181 - (1 - reach) * 29 : -181;
            var help = new Pose(new Vector2(x + offset, height), 0.124f, 0f,
                1 + 0.06f * Mathf.Sin(_f * 0.59f), !a, "attack_boomerang", 14, Raise: -0.36f,
                Stride: 79 * Mathf.Sin(step), Lift: 60 * Mathf.Cos(step));
            if (a)
            {
                var second = Ease(_f, 62, 73);
                var cut = Pulse(_f, 57, 6) + Pulse(_f, 78, 6);
                var rush = new Pose(new Vector2(269 - 42 * cut, -63 + second * 126), 0.164f,
                    Tilt: 0.15f * cut, Clip: "attack_slash",
                    Track: Mathf.Clamp(_f - 50 - second * 21, 0, 24), Light: 0.42f * cut);
                return Blend(rush, help, Ease(_f, 80, 132), 61);
            }
            var warn = new Pose(new Vector2(-258, 58), 0.162f, Squash: 0.81f,
                Right: true, Clip: "buff", Track: 20);
            return Blend(warn, help, Ease(_f, 29, 70), 37);
        }

        var skip = Mathf.Abs(Mathf.Sin(step)) + 3 * Pulse(_f, 91, 6) + 2 * Pulse(_f, 140, 7);
        var shade = new Pose(new Vector2(x - 27, -105 + skip * 5), 0.085f,
            0.12f * Mathf.Sin(_f * 0.37f), 1 - 0.11f * skip, _f < 100, "buff", _f * 1.8f,
            Raise: Pulse(_f, 180, 27), Stride: 89 * Mathf.Sin(step), Lift: 49 * Mathf.Cos(step));
        return Blend(new Pose(new Vector2(255, -57), 0.15f, Clip: "buff", Track: _f),
            shade, Ease(_f, 21, 54), 37);
    }
}
