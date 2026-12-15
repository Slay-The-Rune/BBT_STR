using Godot;
using static BBT_STR.Combat.Patterns.KinArt;
using static BBT_STR.Combat.Patterns.KinMotion;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KinStage
{
    // A fallen follower cannot draw its half. A wisp from the staff travels
    // to that corner, then traces the same route as the missing hand.
    private void LightPen(float start, Vector2 corner, float sign)
    {
        if (!Present(KinRole.Priest) || _f > start + 6) return;
        var from = FlameTip;
        for (var i = 8; i >= 0; --i)
        {
            var age = _f - i * 0.6f;
            if (age < 0 || age > start) continue;
            var t = Ease(age, 0, start);
            var p = Arc(from, corner, t, sign > 0 ? 91 : -156);
            var size = 26 - i * 2;
            Stamp(_ink, i == 0 ? Core : Flash, p, Vector2.One * size, age * 0.36f,
                Opacity(i == 0 ? Ice : Flame, 1 - i / 9f));
        }
    }

    private void PaintLines()
    {
        var inner = Mathf.Lerp(12, 61, Ease(_f, 0, 11));
        var edge = Opacity(Shield, (1 - Ease(_f, 11, 37)) * 0.65f);
        _ink.DrawRect(new Rect2(-inner, -inner, 2 * inner, 2 * inner), edge, false, 2);
        foreach (var lead in new[] { true, false })
        {
            var t = Ramp(_f, lead ? 10 : 13, lead ? 32 : 35);
            var s = lead ? 1f : -1f;
            var start = new Vector2(-61, -61) * s;
            if (!Present(lead ? KinRole.A : KinRole.B)) LightPen(lead ? 10 : 13, start, s);
            if (t <= 0) continue;
            var tip = PenPosition(lead);
            var corner = new Vector2(61, -61) * s;
            var tint = DanmakuArena.FrameGreen;
            if (t < 0.5f) _ink.DrawLine(start, tip, tint, 3);
            else _ink.DrawPolyline([start, corner, tip], tint, 3);
            if (t >= 1) continue;
            Stamp(_ink, Core, tip, new(21, 21), t * 10, Ice);
            for (var i = 0; i < 4; i++)
            {
                var step = Mathf.PosMod(_f + i * 2, 8);
                var p = tip + new Vector2(-step * s * 2, step * (step - 7) * 0.78f);
                Stamp(_ink, Hay, p, new(4, 11), step * 0.68f, Opacity(Sun, 1 - step / 8));
            }
        }
        var shine = Pulse(_f, 37, 7);
        if (shine > 0)
            Stamp(_ink, Flash, Vector2.Up * 53, Vector2.One * (113 - shine * 32), _f * 0.18f, Opacity(Ice, shine));
    }

    private void Footprints()
    {
        foreach (var side in new[] { KinSide.Left, KinSide.Right })
        {
            var on = side == _command;
            var x = Dir(side).X;
            var alpha = on ? 0.94f : 0.41f;
            var at = new Vector2(205 * x, 92);
            var shade = Opacity(on ? Flame : LeafGold, alpha);
            Stamp(_ink, Shadow, at + Vector2.Down * 15, new(49, 11), 0, Opacity(Colors.White, 0.64f));
            for (var i = 0; i < 2; i++)
            {
                var p = at + new Vector2((i - 0.5f) * 18, 6 * i);
                Stamp(_ink, Dirt, p, new(15, 20), x * (0.42f - 0.39f * i), shade);
                if (on) _ink.DrawLine(p + new Vector2(-6, 12), p + new Vector2(6, 12), Shield, 3);
            }
        }
    }

    private void Palm()
    {
        var axis = Dir(_command);
        var p = axis * 66;
        var alpha = Ease(_f, 4, 10) * (1 - Ease(_f, 25, 33));
        if (_answered)
        {
            Stamp(_ink, Flash, p, new(38, 38), _f * 0.21f, Opacity(Ice, alpha * 0.63f));
            return;
        }
        // The open hand has no attack marker and never spends a damage or TP budget.
        Stamp(_ink, Fist, p + axis * 7, new(-axis.X * 27, 27), 0, Opacity(Ice, alpha));
        for (var i = -1; i <= 1; ++i)
        {
            var mark = p + new Vector2(0, i * 14);
            _ink.DrawLine(mark - axis * 8, mark - axis * (12 + 4 * (1 - Math.Abs(i))),
                Opacity(Shield, alpha), 2.5f);
        }
    }

    private void Torch()
    {
        var tip = FlameTip;
        var fire = tip + new Vector2(4, -8);
        var breath = 26 + Mathf.Sin(_f * 0.61f) * 4;
        Stamp(_back, Core, fire, new(breath, breath), 0, Bright);
        for (var i = 0; i < 6; ++i)
        {
            var rise = Mathf.PosMod(_f * 1.5f + i * 9, 49);
            var pos = fire + new Vector2(8 * Mathf.Sin(rise * 0.19f + i), -rise);
            var s = Ramp(rise, 50, 0);
            Stamp(_back, Flash, pos, new Vector2(18, 28) * s, -0.26f + i, Opacity(Flame, s));
        }
    }

    private void SetPiece()
    {
        if (_score.Id == 86)
        {
            Footfalls();
            var t = Ease(_f, 11, 31) * (1 - Ease(RoadTime(_f), _plannedEnd - 49, _plannedEnd - 24));
            for (var i = 0; i < 36; ++i)
            {
                var x = 560 - Mathf.PosMod(_f * (i % 2 == 0 ? 19 : 27) + i * 274, 1120);
                var y = (i % 2 == 0 ? -1 : 1) * (200 + (i * 37 % 81));
                var pos = new Vector2(x, y);
                Stamp(_back, i % 4 == 0 ? Leaf : Hay, pos, new Vector2(28 + i % 5 * 12, 9),
                    0.13f * Mathf.Sin(i + _f), Opacity(Colors.White, 0.68f * t));
            }
        }
        if (_score.Id == 89 && _f < 23)
        {
            // This gust has the same direction as the whole rotated phrase.
            // Leave the tip of the arrival marker unobstructed.
            var edge = Dir(_score.Beats[0].Side);
            for (var i = 0; i < 12; i++)
            {
                var t = Ramp(_f + i * 0.73f, 0, 22);
                var along = 37 + (i * 31 % 116);
                var pos = edge * (72 + 103 * t + 47 * t * t)
                    + edge.Orthogonal() * (i % 2 == 0 ? along : -along);
                Stamp(_back, i % 4 == 0 ? Leaf : Hay, pos, i % 4 == 0 ? new(30, 11) : new(6, 21),
                    edge.Angle() + (i % 4 == 0 ? 0 : 1.57f) + 0.23f * Mathf.Sin(i + _f * 0.38f),
                    Opacity(i % 4 == 0 ? Bright : Sun, 0.88f * (1 - Ease(t, 0.7f, 1))));
            }
        }
        if (_score.GiantHand is { } hand && Present(hand.Outgoing.Group.Role)) WindHand(hand);
    }

    private void Flakes(Vector2 p, float age, int count, float speed)
    {
        var fade = 1 - Ease(age, 3, 10);
        for (var i = 0; i < count; i++)
        {
            var dir = Vector2.FromAngle(i * 2.4f);
            var move = age * (speed * (0.56f + (i % 7) * 0.11f));
            var q = p + dir * move + Vector2.Down * age * (age * 0.68f - 4);
            Stamp(_ink, i % 6 == 0 ? Leaf : Hay, q, new(8, 19), i + age * 0.44f,
                Opacity(i % 3 == 0 ? Bright : Sun, fade));
        }
    }

    private readonly Vector2?[] _skidStarts = new Vector2?[2];

    private void Skid()
    {
        var age = _f - 174;
        if (age is < 0 or > 16 || !Present(KinRole.A)) return;
        var fade = Ease(age, 0, 2) * (1 - Ease(age, 10, 16));
        for (var i = 0; i < 2; i++)
        {
            var foot = Socket(KinRole.A, i == 0 ? "leg_front_ik" : "leg_back_ik", CaughtHook());
            var from = _skidStarts[i] ??= foot;
            var to = foot + Vector2.Down * (i * 4);
            _ink.DrawLine(from, to, Opacity(LeafGold, 0.79f * fade), 2);
            for (var j = 0; j < 7; j++)
            {
                var v = (j + 1) / 7f;
                var dust = from.Lerp(to, v);
                var time = Mathf.Max(0, age - j);
                dust += new Vector2(-time * (2 + i), time * (0.42f * time - 3 - j % 3));
                Stamp(_ink, j % 2 == 0 ? Dirt : Hay, dust, new(9, 12), i + j - time * 0.52f,
                    Opacity(j % 2 == 0 ? LeafGold : Sun, fade * (1 - Ease(time, 4, 10))));
            }
        }
    }

    private void HeldHook(Vector2 center, float size, float angle, Color tint, float alpha)
    {
        if (alpha <= 0) return;
        var scale = new Vector2(1, 1.03f) * size;
        Stamp(_ink, StillHook, center + Vector2.Down * 3, scale, angle, Opacity(Colors.Black, 0.72f * alpha));
        Stamp(_ink, StillHook, center, scale, angle, Opacity(tint, alpha));
    }

    private void Snag()
    {
        var left = _score.Id == 82;
        var start = left ? 67 : 93;
        var wedged = left ? _score.Slam >= 0 : !_score.Intercepted;
        var release = left ? wedged ? _score.Slam + 25 : _score.End - 7 : wedged ? 168 : 189;
        var h = HookPeg();
        if (left && !wedged)
        {
            var fall = Ramp(_f, _score.End - 15, _score.End);
            h += new Vector2(-52 * fall, 206 * fall * fall);
        }
        if (_score.Intercepted) Skid();
        if (!left && _f is >= 164 and < 174) Flakes(h, _f - 164, 16, 10);
        var visible = Ease(_f, start, start + 4) * (wedged
            ? 1 - Ease(_f, release - 1, release) : 1 - Ease(_f, release, release + 6));
        if (visible <= 0) return;
        var caught = _score.Intercepted ? Ease(_f, 170, 175) : 0;
        var axis = _score.Intercepted ? CaughtHook() : h;
        var cord = Hand(KinRole.B);
        var pull = left ? Pulse(_f, 90, 15) + Pulse(_f, 146, 11) : Pulse(_f, 164, 10);
        var slack = 8 + 4 * Mathf.Sin(_f * 0.68f);
        var mid = (cord + axis) / 2 + Vector2.Up * slack * (1 - pull);
        if (axis.DistanceTo(cord) < 252)
            _ink.DrawPolyline([cord, mid, axis], Opacity(LeafGold, visible * 0.85f), 2);
        if (left && Present(KinRole.A) && _score.Slam >= 0 && _f is >= 139 and < 157)
        {
            var releaseHand = Ease(_f, 150, 157);
            var grip = Hand(KinRole.A).Lerp(axis, releaseHand);
            var taut = Opacity(Sun, Ease(_f, 139, 144) * (1 - releaseHand));
            var bend = (axis + grip) * 0.5f + Vector2.Up * (1 - pull + releaseHand) * 19;
            _ink.DrawPolyline([axis, bend, grip], taut, 2.5f);
            if (_f >= 149) Flakes(axis, _f - 149, 12, 10);
        }

        // Jam the hook across the lip. It can rattle but can't spin through
        // the wood. Release the attachment before its next moving sprite.
        var twist = -0.44f + 0.21f * pull + 0.052f * Mathf.Sin(_f * 1.47f);
        var along = left ? Vector2.Right : Vector2.Down;
        var normal = left ? Vector2.Down : Vector2.Left;
        if (caught < 1)
        {
            var tint = Opacity(LeafGold, visible * (1 - caught));
            for (var sign = -1; sign <= 1; sign += 2)
            {
                var rim = h + along * sign * 17;
                _ink.DrawPolyline([rim - normal * 13, rim + normal * 3, rim - along * sign * 6 + normal * 9], tint, 3);
            }
        }
        var size = 46 + 15 * caught;
        // The snagged blade shivers. Once both hands arrive, its weight
        // swings once with their skid and then settles between the palms.
        var settle = 0.73f + 0.22f * Pulse(_f, 175, 4) - 0.16f * Pulse(_f, 181, 5);
        var angle = Mathf.Lerp(twist, settle, caught);
        var metal = new Color(1.36f, 1.45f, 1.48f).Lerp(Ice, pull * 0.73f);
        // The wooden haft is below and to the right of the attachment's
        // centre. Let the head swivel above their joined hands.
        var handle = new Vector2(11, 12).Rotated(angle) * (size / 58 * caught);
        HeldHook(axis - handle, size, angle, metal, visible);
        if (!left && caught < 1) Stamp(_ink, Core, axis, new(17, 17), 0,
            Opacity(Flame, visible * (0.65f + 0.33f * Mathf.Sin(_f * 0.63f))));
    }

    private void Props()
    {
        if (_score.Id is 82 or 88 && Present(KinRole.B)) Snag();
        if (_score.Id == 91 && SplitShield > 0)
        {
            var p = new Vector2(RoofX(_f), -Half.Y + 2);
            var alpha = SplitShield / 13;
            // Only the centre seam is above the hands. The working shadow
            // stays whole even with the two halves at different heights.
            for (var i = -1; i <= 1; i += 2)
            {
                var end = p + new Vector2(i * 8, i * SplitShield);
                Stamp(_ink, Roof, end, new(17, 17), -Mathf.Pi / 2, Opacity(Ice, alpha));
                Stamp(_ink, Core, end, new(14, 15), 0, Opacity(Flame, alpha));
            }
            if (_f >= 146) Flakes(p, _f - 146, 9, 6);
        }
        if (_score.Id == 90 && _score.Slam >= 0 && _f > _score.Slam)
        {
            var age = _f - _score.Slam;
            var pos = new Vector2(-119 + 22 * Mathf.Sin(age * 0.32f), -Half.Y + 0.24f * age * age);
            Stamp(_ink, Hay, pos, new(9, 26), 0.31f * age, Opacity(Sun, 1 - Ease(age, 22, 31)));
        }
        if (_score.Id == 85 && Present(KinRole.A) && _f - _score.Beats[^1].At is > -21 and < 1)
        {
            var p = Dir(_score.Beats[^1].Side) * 238 + Vector2.Down * 39;
            for (var i = 0; i < 13; ++i)
            {
                var age = _f - _score.Beats[^1].At + 21;
                var at = p + new Vector2(age * Mathf.Sin(i * 1.8f) * 4, -age * (i % 5 + 2) + age * age * 0.36f);
                Stamp(_ink, Hay, at, new(8, 16), 0.35f * age + i, Opacity(Sun, 1 - age / 22));
            }
        }
    }
}
