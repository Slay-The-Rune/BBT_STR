using Godot;
using static BBT_STR.Combat.Patterns.KinMotion;
using static BBT_STR.Combat.Patterns.KinArt;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KinStage
{
    private Vector2 Half => _arena.PlayableBounds.Size * 0.5f;
    private Vector2 _startAt;

    private float RoofX(float f)
    {
        if (_score == null) return 0;
        var x = 0f;
        foreach (var shade in _score.Shades)
        {
            if (f < shade.Start) break;
            x = shade.Center(f);
        }
        return x;
    }

    private void DrawRed()
    {
        if (_score.Slam >= 0)
        {
            var age = _f - _score.Slam;
            var fade = 1 - Ease(age, 7, 26);
            if (age < 26)
            {
                Stamp(_back, Roof, new Vector2(46, 0), new(34, 128), 0, Opacity(Colors.White, fade));
                for (var i = 0; i < 13; ++i)
                {
                    var across = new Vector2(0, (i - 6) * 10.2f);
                    var start = new Vector2(-17 - age * (8 + i % 4), 0) + across;
                    _back.DrawLine(start, start + Vector2.Right * (60 + i % 3 * 25),
                        Opacity(i % 3 == 0 ? Shield : Colors.White, 0.53f * fade), 2);
                }
            }
        }
        if (_score.Shades.Count > 0) Lantern();
        // Back-to-front order matters: when the next sweep is already hinted, the
        // current one's physical edge and its flash remain the foreground priority.
        for (var i = _score.Sweeps.Count - 1; i >= 0; i--)
        {
            var sweep = _score.Sweeps[i];
            if (!Present(sweep.Group.Role)) continue;
            var until = sweep.Start - _f;
            if (until <= -6 || until > 24 && !(i == 0 && _score.Slam < 0)) continue;
            var next = i > 0 && _f < _score.Sweeps[i - 1].Start + 6;
            SweepZone(sweep, until, next);
        }
    }

    private void Lantern()
    {
        var width = _score.Shades[0].Width;
        var center = new Vector2(RoofX(_f), -Half.Y + 2);
        KinShade? current = null, next = null;
        foreach (var shade in _score.Shades)
        {
            if (shade.Lit(_f)) current = shade;
            else if (_f < shade.Start && _f >= shade.Start - 24) next = shade;
        }

        // The next light can be primed while the current one is still on.
        // Never paint two overlapping danger fields into the same shadow.
        if ((current ?? next) is { } field)
        {
            var lit = current.HasValue;
            var live = !_spent.Contains(new KinGroup(KinRole.Priest, field.Part));
            var charge = Ease(_f, field.Start - 24, field.Start);
            var power = (lit ? 1 : 0.14f + 0.25f * charge) * (live ? 1 : 0.38f);
            var flare = Pulse(_f, field.Start, 7);
            for (var side = -1; side <= 1; side += 2)
            {
                var edge = center.X + side * width * 0.5f;
                Curtain(edge, side, power, lit, flare);
            }
            if (_f < field.Stop || next.HasValue)
            {
                var guide = _f < field.Stop ? field : next!.Value;
                var travel = Math.Sign(guide.To - guide.From);
                for (var i = 0; i < 3; ++i)
                {
                    var tip = center + new Vector2(travel * (width * 0.5f + 13 + i * 10), 26);
                    var v = new Vector2(-6 * travel, 5);
                    var pulse = 0.65f + 0.35f * Mathf.Cos(i * 1.8f - _f * 0.52f);
                    _back.DrawPolyline([tip + v, tip, tip + v * new Vector2(1, -1)], Opacity(Ice, pulse), 3);
                }
                _back.DrawLine(new Vector2(guide.To, Half.Y - 8), new Vector2(guide.To, Half.Y), Ice, 4);
            }

            var mount = center + Vector2.Up * 8;
            var origin = Eye;
            var span = mount - origin;
            if (lit)
            {
                // This is the installed priest's eye beam and electrical corona.
                // The centre spark is the impact, not a second hitbox.
                var pulse = 0.5f + 0.5f * Mathf.Sin(_f * 1.22f);
                var mid = origin + span * 0.5f;
                Stamp(_back, Glow, mid, new(span.Length(), 121), span.Angle(),
                    Opacity(Flame, power * 0.39f));
                Ray(_back, origin, mount, 41 + flare * 34 + 8 * pulse, Opacity(Colors.White, power * 0.87f));
                Stamp(_back, Static, mid, new(span.Length(), 24 + 21 * pulse), span.Angle(), Opacity(Ice, 0.63f * power));
                var flash = 51 + 45 * flare + 6 * pulse;
                Stamp(_back, Burst, mount, new(flash * 1.35f, flash), _f * 0.21f, Opacity(Colors.White, power));
                Stamp(_back, Glow, mount, Vector2.One * (164 + 160 * flare), 0, Opacity(Flame, power * 0.64f));
                for (var i = 0; i < 12; ++i)
                {
                    var age = Mathf.PosMod(_f + 7 * i, 12);
                    var across = (i % 2 == 0 ? 1 : -1) * age * (6 + i % 5);
                    var at = mount + new Vector2(across, age * (0.6f * age - 6 - i % 5));
                    Stamp(_back, i % 4 == 0 ? Leaf : Hay, at, new(6 + i % 4, 17), 0.41f * age + i,
                        Opacity(Sun, power * (1 - age / 12)));
                }
            }
            if (next is { } ready)
            {
                var t = Ease(_f, ready.Start - 19, ready.Start);
                Stamp(_back, Glow, origin, Vector2.One * (55 + 172 * t), 0, Opacity(Flame, t));
                Stamp(_back, Flash, origin, Vector2.One * (31 + 69 * t), -0.32f * _f, Opacity(Ice, t));
                if (!lit) Ray(_back, origin, mount, 4, Opacity(Shield, t * 0.74f));
            }
        }

        var spread = Ease(_f, 0, 24);
        if (spread < 1)
        {
            var p = Arc(_startAt + new Vector2(23, 0), center, spread, 37);
            Stamp(_back, Roof, p, new(9 + spread * 7, Mathf.Lerp(33, width, spread)),
                -Mathf.Pi / 2 * spread, Colors.White);
        }
        var split = _score.Id == 91 ? SplitShield : 0;
        Canopy(center, width, split, 0.21f + 0.79f * spread);
    }

    private float SplitShield => 13 * Ease(_f, 122, 139) * (1 - Ease(_f, 142, 158));

    private void Curtain(float edge, int side, float power, bool lit, float flare)
    {
        var extent = Half.X - edge * side;
        var reach = Half.Y;
        var top = new Vector2(edge, -reach);
        var foot = new Vector2(edge, reach);
        var far = Vector2.Right * (extent * side);
        // Pool of light on the floor, strongest at the occluding edge.
        var crown = Opacity(new Color("39eba3"), power * 0.44f);
        var pool = Opacity(new Color("3e9987"), power * 0.25f);
        _back.DrawPolygon([top, top + far, foot + far, foot],
            [crown, Opacity(Flame, power * 0.16f), pool, Opacity(Flame, power * 0.32f)]);

        if (lit)
        {
            // Project a fan of uneven light shafts through the straw. Endpoints
            // stay in this half-plane, even at the last 16 px next to the wall.
            var count = Mathf.CeilToInt(extent / 29);
            for (var j = 0; j < count; ++j)
            {
                var wave = Mathf.Sin(j * 21.3f + side + _f * 0.22f);
                var span = extent / count;
                var x = (j + 0.5f + 0.11f * wave) * span;
                var thickness = span * (0.22f + 0.13f * (1 + wave));
                var a = top + Vector2.Right * side * x;
                var b = foot + Vector2.Right * side * Mathf.Min(extent - thickness, x * 1.31f + 7);
                var dx = Vector2.Right * side * thickness;
                var soft = Opacity(Flame, power * (0.13f + flare * 0.1f));
                var hot = Opacity(Ice, power * (0.16f + wave * 0.05f));
                _back.DrawPolygon([a - dx, a + dx, b + dx * 0.4f, b - dx * 0.4f], [soft, soft, hot, hot]);
                var t = Mathf.PosMod(_f * (0.04f + j % 4 * 0.009f) + j * 0.41f, 1);
                var wisp = a.Lerp(b, t);
                _back.DrawLine(wisp, a.Lerp(b, Mathf.Min(t + 0.17f, 1)), Opacity(Ice, 0.67f * power), 2);
            }
            var glint = 0.7f + 0.23f * Mathf.Sin(0.77f * _f + side);
            Ray(_back, top, foot, 15 + 8 * glint, Opacity(Colors.White, glint * power));
            Stamp(_back, Glow, foot + far * 0.5f, new(extent, 38), 0, Opacity(Flame, power * 0.66f));
            Stamp(_back, Flash, foot, new(31, 20), _f * 0.22f, Opacity(Ice, power * glint));
        }
        _back.DrawLine(top, foot, Opacity(Shield, 0.59f + power * 0.41f), lit ? 2.5f : 1.5f);
    }

    private void SweepZone(KinSweep sweep, float remaining, bool upcoming)
    {
        var h = Half;
        var lower = sweep.Below;
        var y = lower ? 10 : -10;
        var active = remaining <= 0;
        var live = !_spent.Contains(sweep.Group);
        var opacity = (upcoming ? 0.34f : 1) * (live ? 1 : 0.51f);
        var power = 1 - Ramp(remaining, 0, 24);
        var alpha = active ? 0.43f : 0.06f + 0.13f * power;
        var color = live ? active ? new Color("ff8b42") : Warning : Quiet;
        var edge = Opacity(color, opacity * (active ? 1 : 0.54f + 0.45f * power));
        var tint = Opacity(color, opacity * alpha);
        var zone = new Rect2(-h.X, lower ? -h.Y : y, h.X * 2, h.Y + 10);
        _back.DrawRect(zone, tint);
        _back.DrawLine(new Vector2(-h.X, y), new Vector2(h.X, y), edge, active ? 5 : 2);
        if (sweep.MinX > -h.X || sweep.MaxX < h.X)
        {
            var atLeft = sweep.MinX > -h.X;
            var cut = atLeft ? sweep.MinX : sweep.MaxX;
            var strip = new Rect2(atLeft ? -h.X : cut, lower ? y : -h.Y, h.X - Mathf.Abs(cut), h.Y - 10);
            _back.DrawRect(strip, tint);
            _back.DrawLine(new Vector2(cut, y), new Vector2(cut, lower ? h.Y : -h.Y), edge, active ? 5 : 2);
        }
        var mid = zone.GetCenter();
        var sign = lower ? -1 : 1;
        var role = sweep.Group.Role;
        var slash = sweep.Group.Part == KinPart.Slash;
        var light = role == KinRole.Priest;
        var direction = _score.Id == 91 && role == KinRole.A ? -1 : 1;
        if (!light && !slash)
        {
            // The hook which went out on the left must return from the right.
            foreach (var past in _score.Sweeps)
            {
                if (past.Start >= sweep.Start) break;
                if (past.Group.Role == role) direction *= -1;
            }
        }
        var start = mid + Vector2.Left * (h.X + 16) * direction;
        var spark = start + Vector2.Right * 33 * direction;
        var colorFx = live ? Sun : Quiet;
        if (!active)
        {
            if (!upcoming)
            {
                var flash = 0.69f + 0.31f * Mathf.Sin(_f * 0.67f);
                Stamp(_back, Alert, spark, new Vector2(18, 28), 0, Opacity(Colors.White, flash * opacity));
            }
            var hint = start + new Vector2(-direction * 7 * Pulse(remaining, 4, 4), sign * 7);
            if (!light && !slash)
            {
                var root = role == KinRole.B && _score.Id == 91
                    ? Socket(role, "hand_front", Hand(role)) : Hand(role);
                var stuck = _score.Id == 82 && direction > 0 && _score.Slam >= 0;
                if (stuck)
                    hint = Arc(HookPeg(), hint, Ease(_f, _score.Slam + 25, _score.Slam + 34), 38);
                if (_score.Id is 83 or 91 or 82 && (!stuck || _f >= _score.Slam + 25))
                {
                    // Route the sling outside of the SOUL's playing area.
                    var knot = new Vector2(hint.X, -h.Y - 16);
                    var tension = 0.34f + power * 0.4f;
                    var twine = Opacity(LeafGold, opacity * tension);
                    if (Mathf.Abs(root.X) < h.X || root.X * hint.X < 0)
                    {
                        var tip = new Vector2(root.X, -h.Y - 30);
                        _back.DrawPolyline([root, tip, knot, hint], twine, 2);
                    }
                    else _back.DrawLine(root, hint, twine, 2);
                }
                if (!stuck || _f >= _score.Slam + 25)
                {
                    var turn = stuck ? _f - _score.Slam - 25 : _f;
                    Stamp(_back, Hook, hint, new(35, 40), -0.44f + turn * direction * 0.42f, Opacity(Bright, opacity));
                }
            }
            else
            {
                if (light) Ray(_back, new Vector2(hint.X, -h.Y), hint, 5 + 13 * power, edge);
                Stamp(_back, light ? Flash : Slash, hint, new(40 * direction, 52), light ? _f * 0.39f : 0,
                    Opacity(colorFx, opacity * (0.25f + power * 0.75f)));
            }

            for (var j = 0; j < 7; j++)
            {
                var x = (Mathf.PosMod(_f * 3.5f + 56 * j, h.X * 2) - h.X) * direction;
                var at = new Vector2(x, y + sign * (8 + 7 * (j % 2)));
                var length = Mathf.Min(23, h.X - x * direction);
                _back.DrawLine(at, at + Vector2.Right * length * direction, edge, 2);
            }
            return;
        }

        // The moving hook leads a full-width cut. The entire telegraphed half
        // lights at once because its contact window is six ticks, not a moving dot.
        var t = -remaining / 6;
        var contact = start.Lerp(new Vector2(-start.X, mid.Y), t);
        var spin = direction * (_f * 0.56f);
        var arc = Mathf.Sin(Mathf.Pi * t);
        var trail = live ? new Color("ffb64f") : Quiet;
        var ends = new Vector2(h.X, 0);
        var glint = Opacity(colorFx, opacity * (0.62f + 0.25f * arc));
        _back.DrawLine(mid - ends, mid + ends, edge, 6);
        Stamp(_back, Glow, mid, new(2 * h.X, 151), 0, Opacity(trail, 0.83f * opacity));
        for (var j = 0; j < 6; ++j)
        {
            var dy = sign * (15 + 23 * j);
            var r = Mathf.PosMod(j * 73 + _f * 49, 2 * h.X) - h.X;
            var a = new Vector2(Mathf.Max(-h.X, r - 145) * direction, y + dy);
            var b = new Vector2(r * direction, y + dy + sign * 4);
            _back.DrawLine(a, b, Opacity(trail, opacity * (1 - j * 0.097f)), 2 + j % 2);
        }
        Stamp(_back, Slash, contact, new(-direction * 135, sign * 130), 0, glint);
        if (!light && !slash)
            Stamp(_back, Hook, contact, new(60, 68), spin, Opacity(colorFx, opacity));
        if (light) Stamp(_back, Burst, contact, new(136, 118), spin, glint);
        var front = new Vector2(contact.X, y);
        Stamp(_back, Flash, front, new(44, 39), spin, glint);
        for (var i = 0; i < 7; ++i)
        {
            var offset = new Vector2(-direction * (15 + i * 21), sign * (8 + i * 13 % 53));
            var p = front + offset;
            if (Mathf.Abs(p.X) < h.X)
                Stamp(_back, Hay, p, new(9, 23), spin + i, glint);
        }
    }

    private void Canopy(Vector2 center, float width, float split, float alpha)
    {
        var color = Opacity(Colors.White, alpha);
        for (var i = -1; i <= 1; i += 2)
        {
            var piece = center + new Vector2(i * width / 4, i * split);
            Stamp(_back, Roof, piece, new(16, width / 2 + 2), -Mathf.Pi / 2, color);
        }
        if (split > 1)
        {
            var breakAt = center + Vector2.Down * split;
            var shimmer = Mathf.Min(0.86f, split / 13);
            Stamp(_back, Static, center, new(27, 2 * split), 0.64f, Opacity(Ice, alpha * shimmer));
            Stamp(_back, Flash, breakAt, new(22, 18), _f * 0.27f, Opacity(Ice, alpha * 0.8f));
        }
        _back.DrawLine(center - Vector2.Right * width / 2, center + Vector2.Right * width / 2,
            Opacity(Shield, alpha * (1 - split * 0.065f)), 4);
    }

    private float FoldProgress => Ease(_f, 1, 20);
    private Vector2 FoldCenter => new(RoofX(300) * (1 - FoldProgress),
        -Half.Y + 2 + (Half.Y - 50) * FoldProgress);

    private void RoofFold()
    {
        var t = FoldProgress;
        var width = _score?.Shades.Count > 0 ? _score.Shades[0].Width : 96;
        var center = FoldCenter;
        Canopy(center, Mathf.Lerp(width, 128, t), 0, 1);
        var tint = Opacity(DanmakuArena.FrameGreen, t);
        _back.DrawRect(new Rect2(-61, -61, 122, 122), tint, false, 2);
        if (_f > 14)
            Stamp(_back, Flash, center, Vector2.One * (62 + _f * 3), _f * 0.25f,
                Opacity(Bright, Pulse(_f, 19, 5)));
    }
}
