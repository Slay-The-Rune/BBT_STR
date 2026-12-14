using Godot;
using static BBT_STR.Combat.Patterns.KinArt;
using static BBT_STR.Combat.Patterns.KinMotion;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KinStage
{
    // A single seed travels along the outside of the box and sheds the smaller
    // contacts. Only its last pass consumes the seed. Moving shots never originate
    // at the SOUL, even if two successive beats arrive on the same side.
    private readonly Dictionary<KinGroup, Vector2> _launch = [];
    private readonly Dictionary<KinBeat, Vector2> _kicks = [];

    private void LatchLaunches()
    {
        for (var i = 0; i < _score.Beats.Count; ++i)
        {
            var beat = _score.Beats[i];
            var group = beat.Group;
            var role = group.Role;
            if (!Present(role)) continue;
            if (group.Part == KinPart.Slash)
            {
                if (!beat.Last && _f >= beat.At - 22 && !_kicks.ContainsKey(beat))
                    _kicks.Add(beat, Socket(role, "hand_front", Hand(role)));
                continue;
            }
            if (_launch.ContainsKey(group) || _f < beat.At - Lead(group.Part)) continue;
            var from = group.Part switch
            {
                KinPart.Frail or KinPart.Weak => Socket(role, "grenade_node", Hand(role)),
                KinPart.Out => Socket(role, "weapon_sickle", Hand(role)),
                KinPart.Back when _score.Id == 92 => HeldHook(),
                KinPart.Back when _score.Id == 88 => HookPeg(),
                KinPart.Back => ReturnBend(role),
                _ => Eye
            };
            _launch[group] = from;
        }
    }

    private static int Lead(KinPart part) => part switch
    {
        KinPart.Out => 16,
        KinPart.Back => 20,
        KinPart.Frail or KinPart.Weak => 21,
        _ => 22
    };

    private Vector2 ReturnBend(KinRole role)
    {
        var b = _score.Beats.FindLast(e => e.Group.Role == role && e.Group.Part == KinPart.Out);
        return b == default ? Hand(role) : Dir(b.Side) * 239;
    }

    private static Vector2 Rim(Vector2 a, Vector2 b, float t, int spin = 1)
    {
        if (t <= 0) return a;
        if (t >= 1) return b;
        var angle = Mathf.AngleDifference(a.Angle(), b.Angle());
        if (Math.Abs(angle) > Mathf.Pi - 0.04f) angle = Mathf.Pi * spin;
        var axis = Vector2.FromAngle(a.Angle() + angle * t);
        var bulge = 4 * t * (1 - t);
        var radius = Mathf.Lerp(a.Length(), b.Length(), t);
        var lip = 196 / Mathf.Max(Mathf.Abs(axis.X), Mathf.Abs(axis.Y));
        return axis * Mathf.Max(radius + bulge * 18, lip * Mathf.Min(1, bulge * 2));
    }

    private Vector2 Traverse(KinBeat beat, Vector2 from, int first, float f)
    {
        var t = Ramp(f, first, beat.At - 14);
        var to = Projectile(beat, beat.At - 14);
        if (beat.Fold)
        {
            if (t <= 0) return from;
            // This longer, straw-coloured arc starts on the *other* side.
            var turn = 1 - t;
            var swing = (beat.At & 1) == 0 ? 1 : -1;
            var source = Projectile(beat, beat.At - 26);
            return t < 0.37f ? Rim(from, source, t / 0.37f, swing)
                : Projectile(beat, beat.At - 14 - turn / 0.63f * 12);
        }
        return Rim(from, to, t, (beat.At & 1) == 0 ? -1 : 1);
    }

    private void FeedShots()
    {
        if (_score.Beats.Count == 0) return;
        var beats = _score.Beats;
        for (var i = 0; i < beats.Count; ++i)
        {
            var b = beats[i];
            var g = b.Group;
            if (!Present(g.Role)) continue;
            if (_score.Id == 66 && g.Part == KinPart.Back && _f < _score.ChooseAt) continue;
            var first = i == 0 || beats[i - 1].Group != g;
            var outOfHand = first || g.Part == KinPart.Slash;
            if (g.Part == KinPart.Slash && b.Last) continue;
            var lead = g.Part == KinPart.Slash ? 22 : Lead(g.Part);
            var start = outOfHand ? b.At - lead : beats[i - 1].At - 14;
            var end = b.At - 14;
            if (first && g.Part == KinPart.Back && _score.Id == 92) start = 94;
            if (_f < start || _f >= end) continue;
            var active = !_spent.Contains(g);
            var alpha = active ? 1 : 0.55f;
            var color = !active ? Quiet : b.Fold ? Sun : Bright;
            var origin = outOfHand
                ? (g.Part == KinPart.Slash ? _kicks.GetValueOrDefault(b) : _launch.GetValueOrDefault(g))
                : Projectile(beats[i - 1], start);
            if (g.Part is KinPart.Light1 or KinPart.Light2 or KinPart.Light3)
            {
                FeedBeam(b, start, end, origin, active);
                continue;
            }
            float intensity = first ? 1 : 0.81f;
            var p = Traverse(b, origin, start, _f);
            for (var k = 5; k > 0; k--)
            {
                var prior = Traverse(b, origin, start, Mathf.Max(start, _f - k * 0.46f));
                var after = Traverse(b, origin, start, Mathf.Max(start, _f - (k - 1) * 0.46f));
                if ((after - prior).LengthSquared() < 0.8f) continue;
                if (g.Part is KinPart.Frail or KinPart.Weak)
                    Ray(_back, prior, after, 11 + (6 - k) * 4, Opacity(color, 0.1f * (6 - k) * alpha));
                else
                {
                    Stamp(_back, g.Part == KinPart.Slash ? Slash : Hook, prior, new(34, 34),
                        _f * 0.57f - k * 0.31f, Opacity(color, (0.25f - 0.04f * k) * alpha));
                    Stamp(_back, Hay, prior, new(6, 19), (after - prior).Angle() - 1.5f, Opacity(Sun, 0.75f * alpha));
                }
            }
            if (g.Part is KinPart.Frail or KinPart.Weak)
            {
                var size = Mathf.Lerp(37, b.Last ? 43 : 30, Ramp(_f, start, end));
                var squash = g.Part == KinPart.Weak ? 1.28f + 0.19f * Mathf.Cos(_f * 0.37f) : 1;
                Stamp(_back, Ball, p, new Vector2(squash, 1 / squash) * size,
                    _f * 0.11f, Opacity(color, alpha));
                if (active && first)
                    Stamp(_back, Flash, p, Vector2.One * 61, _f * 0.22f,
                        Opacity(Flame, 0.65f * (1 - Ramp(_f, start, end))));
            }
            else
                Stamp(_back, g.Part == KinPart.Slash ? Slash : Hook, p, new(38, 42),
                    _f * 0.62f, Opacity(color, intensity * alpha));
        }
    }

    // Light is projected from the eye through the shadow, then the separate
    // glints move inwards. No aiming line ever sweeps across the SOUL.
    private void FeedBeam(KinBeat beat, int start, int end, Vector2 from, bool live)
    {
        var theater = _score.Id == 87 && Present(KinRole.A);
        var lamp = theater ? new Vector2(104, -237) : Eye;
        var color = live ? Flame : Quiet;
        var used = Ramp(_f, start, end);
        var at = Traverse(beat, from, start, _f);
        var source = theater && start == beat.At - 22 ? lamp : from;
        if (theater) at = Traverse(beat, source, start, _f);
        var energy = 0.25f + 0.57f * Mathf.Sin(used * Mathf.Pi);
        for (var i = 1; i <= 4; ++i)
        {
            var behind = Traverse(beat, source, start, _f - i * 0.61f);
            Ray(_back, behind, at, 18 - i * 2, Opacity(color, 0.28f * energy));
            at = behind;
        }
        var tip = Traverse(beat, source, start, _f);
        Stamp(_back, Flash, tip, new(41, 37), _f * 0.26f, Opacity(beat.Fold ? Sun : Ice, energy));
    }

    private Vector2 HookPeg() => _score.Id == 82
        ? new Vector2(-120, -Half.Y + 4)
        : new Vector2(Half.X + 10, -55);

    private Vector2 CaughtHook()
    {
        // Both palms share this stop. The extra five pixels rebound with the hook.
        var slide = Ease(_f, 171, 183);
        return HookPeg() + new Vector2(107 * slide - 5 * Ease(_f, 183, 187), 14 * slide);
    }

    private static Vector2 HeldHook() => new(26, -217);

    private void DrawRebounds()
    {
        foreach (var hit in _strikes)
        {
            var b = hit.Beat;
            var time = _f - b.At;
            if (!b.Last || b.Group.Part is not (KinPart.Out or KinPart.Back) || time < 0 || time > 14
                || !Present(b.Group.Role)) continue;
            var sticks = b.Group.Part == KinPart.Out && _score.Id is 82 or 88;
            var held = b.Group.Part == KinPart.Out && _score.Id == 92;
            var v = Ramp(time, 0, held ? 7 : 12);
            var a = Dir(b.Side) * (hit.Blocked ? 61 : 21);
            var to = sticks ? HookPeg() : held ? HeldHook()
                : b.Group.Part == KinPart.Back ? Hand(b.Group.Role) : ReturnBend(b.Group.Role);
            if (time > 12 && (sticks || held)) continue;
            var bounce = Arc(a, to, 1 - (1 - v) * (1 - v), 37);
            var alpha = (hit.Live ? 1 : 0.51f) * (1 - Ease(v, 0.72f, 1));
            Stamp(_back, Hook, bounce, new(43, 49), -_f * 0.62f, Opacity(Bright, alpha));
            if (time < 6 && hit.Blocked)
                Stamp(_back, Hay, bounce + Vector2.Down * 18, new(9, 23), _f * 0.5f, Opacity(Sun, alpha));
        }
    }
}
