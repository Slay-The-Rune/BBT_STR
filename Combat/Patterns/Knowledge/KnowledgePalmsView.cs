using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private void InArms()
    {
        if (_scene == Vision.Carry || _scene == Vision.Prophecy && _palmsTime < -5)
        {
            var a = _carry;
            for (int i = 1; i < 8; i++) Ring(_ink, Mid, i * 19, A(Gold, .14f * a));
            for (int i = 0; i < 7; i++)
            {
                var j = Mathf.PosMod(i * 35 + _clock * 26, 220);
                var p = Mid + Down * (j - 110);
                Heart(_ink, p + Right * 75, 17, A(Ivory, .21f));
                Heart(_ink, p - Right * 75, 17, A(Ivory, .21f));
            }
            if (_knot) Star(_ink, _plan.Gap(2), 25, Sea);
            if (_full)
                for (int i = 0; i < 5; i++)
                    Diamond(_ink, Mid + Right * (i - 2) * 23 + Down * 108, 6, A(Gold, a));
            return;
        }
        var showing = _scene == Vision.Prophecy;
        var cue = showing ? (_elapsed < Beat * 3 ? (int)(_elapsed / Beat) : 0) : Math.Clamp((int)(_palmsTime / Accent), 0, 2);
        var age = showing ? _elapsed - cue * Beat : _palmsTime - cue * Accent;
        var next = Math.Min(2, cue + 1);
        var point = _plan.Gap(cue);
        var color = showing ? Gold : Berry;
        var heat = showing ? .27f + .2f * Ease(1 - age / Beat) : .93f * Ease(1 - age / .32f);
        PrintHand(cue, color, heat);
        if (cue == 0) RejectedPage(showing, age);
        // No edits after this tell. The projection uses the same fixed gap
        // and full box as the collision, including the final circular aperture.
        var fade = showing ? 1 : Ease((.69f - _palmsTime) * 7);
        for (int i = 0; i < 32; i++)
        {
            var seed = new Vector2(17 + (i * 71) % 301, 19 + (i * 113) % 299);
            if (_memory.Footsteps.Length != 0 && cue == 0)
                seed = Mid + _memory.Footsteps[(i * 7) % _memory.Footsteps.Length] * 282 + Dir(i * 2.4f) * 21;
            var ghost = seed.Lerp(_plan.Gap(next), showing ? Sat(age / Beat) * .45f : 0);
            if (ghost.DistanceTo(point) < 33 || ghost.DistanceTo(P) < 28) continue;
            var dead = _plan.Touches(cue, ghost, Vector2.One * 8);
            var f = dead ? Ease(age * (showing ? 4 : 7)) : 0;
            Heart(_ink, ghost, 15, A(dead ? Ivory : Sea, (1 - f) * fade * .56f), 12 * f);
        }

        if (showing)
        {
            var end = _plan.Gap(2);
            for (int i = 0; i < 2; i++)
            {
                var a = _plan.Gap(i);
                var b = _plan.Gap(i + 1);
                if (a == b) continue;
                var arc = a.Lerp(b, .5f) + Down * (i == 0 ? -40 : 40);
                for (int j = 0; j < 11; j++)
                {
                    float u = j / 11f;
                    var dot = a.Lerp(arc, u).Lerp(arc.Lerp(b, u), u);
                    _ink.DrawCircle(dot, i == cue ? 2 : 1, A(Sea, .83f));
                }
            }
            Ring(_ink, end, KnowledgePalms.Radius, A(Sea, .65f), 2);
            var demo = _elapsed >= Beat * 3 ? _plan.Gap(0) : point.Lerp(_plan.Gap(next), Ease((age / Beat - .44f) * 2.1f));
            Heart(_ink, demo, 25, A(Sea, .89f));
            if (cue == 2)
            {
                var other = _plan.Gap(_knot ? 0 : 1);
                var split = Ease(age / Beat);
                Heart(_ink, other, 24, A(Berry, 1 - split), 15 * split);
            }
            var countdown = Sat(-_palmsTime / (3 * Beat));
            _ink.DrawRect(new Rect2(Size.X * (1 - countdown) / 2, Size.Y - 7, Size.X * countdown, 5), Sea);
        }
        else if (cue < 2)
        {
            var target = _plan.Gap(next);
            Ring(_ink, target, 23, Sea, 3);
            Star(_ink, target, 16, Ivory);
        }
        if (_contacts != 0)
        {
            Line(_ink, P + new Vector2(-14, 28), P + new Vector2(20, 19), Berry, 4);
            Line(_ink, P + new Vector2(-12, 33), P + new Vector2(12, 26), Ivory, 1);
        }
    }

    private void RejectedPage(bool showing, float age)
    {
        // The rejected page, not the debuff left on its reader, determines
        // what he learned. Both inscriptions share the same locked aperture.
        var fork = _memory.Pages.Any(p => p.Index == 0);
        var crack = _memory.Pages.Any(p => p.Index == 1);
        var route = _memory.Footsteps;
        var eye = _memory.Local;
        var center = _plan.Gap(0);
        var old = route.Length > 0 ? Mid + route[0] * 258 : Mid;
        var a = showing ? .65f : 1 - Ease(age / Accent);
        for (int i = 1; i < 24; i++)
        {
            var next = route.Length == 0 ? Mid : Mid + route[i * (route.Length - 1) / 23] * 258;
            if (crack)
            {
                var tip = next + Dir(i * 2.4f) * (i % 3 == 0 ? 31 : 9);
                Line(_ink, old, next, A(Gold, a * .73f), 2);
                Line(_ink, next, tip, A(Ivory, a * .72f), 1.4f);
                if (i % 3 == 0) Line(_ink, tip, tip + Dir(i * 2.4f + .73f) * 12, A(Ivory, a * .61f), 1);
                if (showing && i == 1 && eye is { Insight: true, Index: 1 })
                {
                    Star(_ink, old, 20, Ivory);
                    Line(_ink, old, center, A(Sea, .7f));
                }
            }
            if (fork && i % 3 == 0)
            {
                var v = Dir(i * 2.4f + age * .7f) * 41;
                for (int side = -1; side <= 1; side += 2)
                {
                    var q = (next + v * side).Clamp(Vector2.One * 11, Size - Vector2.One * 11);
                    Line(_ink, next, q, A(Plum, a * .73f), 1.5f);
                    Heart(_ink, q, 18, A(Plum, a), showing ? 0 : age * 53);
                }
                if (showing && eye is { Insight: true, Index: 0 }) Line(_ink, next, center, A(Sea, .52f));
            }
            old = next;
        }
    }

    private void PrintHand(int cue, Color tone, float power)
    {
        var g = _plan.Gap(cue);
        var pigment = A(tone, .57f * power);
        var edge = A(Ivory, Sat(power * 2.45f));
        if (cue < 2)
        {
            var width = _plan.HalfWidth(cue);
            for (var side = -1; side <= 1; side += 2)
            {
                var x = g.X + side * width;
                var rect = new Rect2(side < 0 ? 0 : x, 0, side < 0 ? x : Size.X - x, Size.Y);
                _ink.DrawRect(rect, pigment);
                var p = new Vector2(x, 0);
                Line(_ink, p, p + Down * Size.Y, edge, 4);
                for (int i = 0; i < 5; i++)
                {
                    var q = new Vector2(x + side * (18 + i * 29), Mid.Y);
                    if (q.X < 10 || q.X > Size.X - 10) continue;
                    _ink.DrawSetTransform(q, -Mathf.Pi / 2);
                    Text(_ink, Vector2.Zero, _lines[(i + 2 * cue) % _lines.Count], 21, A(Ivory, .6f * power), Size.Y - 20);
                    _ink.DrawSetTransform(Vector2.Zero);
                }
                var knot = new Vector2(x, g.Y);
                Diamond(_ink, knot, 10, edge);
            }
        }
        else
        {
            // Cut the letter out of the solid palm.
            var radius = KnowledgePalms.Radius;
            _ink.DrawRect(new Rect2(Vector2.Zero, Size), pigment);
            _ink.DrawCircle(g, radius, Ink);
            Ring(_ink, g, radius, edge, 3);
            Ring(_ink, g, radius + 6, A(Sea, power), 2);
            Rays(_ink, g, radius + 8, 137, 64, _clock * .6f, A(Ivory, power * .6f), 4);
            for (int i = 0; i < 8; i++)
                Star(_ink, g + Dir(i * Mathf.Pi / 4 + _clock * .6f) * 112, 10, edge);
        }
    }

    private void DrawPressure()
    {
        if (_scene is not (Vision.Prophecy or Vision.Prayers) || _palmsTime < -5) return;
        var index = _scene == Vision.Prophecy ? (_elapsed < Beat * 3 ? (int)(_elapsed / Beat) : 0)
            : Math.Clamp((int)(_palmsTime / Accent), 0, 2);
        var a = Ease((.69f - _palmsTime) * 7);
        _rim.DrawRect(new Rect2(Mid.X - 185, -80, 370, 52), A(Ink, .92f * a));
        for (int i = 0; i < 3; i++)
        {
            var x = Mid.X + 122 * (i - 1);
            var pos = new Vector2(x, -55);
            var c = index == i ? (i == 2 && _knot ? Sea : Ivory) : A(Gold, .79f);
            Text(_rim, pos, T(i == 0 ? "past" : i == 1 ? "now" : "future"), i == index ? 30 : 23, A(c, a), 112, true);
            if (i == index) Line(_rim, pos + new Vector2(-40, 19), pos + new Vector2(40, 19), A(c, a), 3);
        }
        var start = _plan.Gap(0);
        if (_scene == Vision.Prophecy)
        {
            var next = _plan.Gap(index);
            var path = new Vector2(next.X, index == 0 ? -18 : Size.Y + 18);
            Diamond(_rim, path, 9, Sea);
            // The first stance remains visible even during the last preview.
            Ring(_rim, start, 21, Sea, 2.5f);
            Line(_rim, start - Right * 7, start + Right * 7, Sea, 2);
            Line(_rim, start - Down * 7, start + Down * 7, Sea, 2);
            if (_knot) Star(_rim, _plan.Gap(2) + Down * 31, 12, Sea);
            // Make the turn (or the lack of one) legible before the first
            // accent without printing directions on top of the player.
            var origin = new Vector2(Mid.X, Size.Y + 42);
            _rim.DrawRect(new Rect2(origin - new Vector2(123, 21), new Vector2(246, 42)), A(Ink, .89f));
            for (int i = 0; i < 3; i++)
            {
                var b = origin + Right * (i - 1) * 77;
                var hue = i == index ? Ivory : A(Sea, .7f);
                var aim = (_plan.Gap(i).X - _plan.Center.X) * .67f;
                if (i < 2)
                    _rim.DrawRect(new Rect2(b + new Vector2(aim - 4, -12), new Vector2(8, 24)), hue);
                else Ring(_rim, b + Right * aim, 10, hue, 3);
                if (i == 0 || i == 1 && !_knot)
                {
                    var end = b + Right * 38;
                    var x = Right * (i == 0 ? -1 : 1) * _plan.Side;
                    Line(_rim, end - x * 14, end + x * 14, hue, 2.4f);
                    Line(_rim, end + x * 14, end + x * 5 + Down * 7, hue, 2.4f);
                    Line(_rim, end + x * 14, end + x * 5 - Down * 7, hue, 2.4f);
                }
                else if (i == 1)
                    for (int s = -1; s <= 1; s += 2)
                        Line(_rim, b + Right * (38 + s * 4) - Down * 8, b + Right * (38 + s * 4) + Down * 8, Gold, 3);
            }
            return;
        }
        // The middle pair crosses in front of the frame. Punch the promised
        // corridor back through the palms, below the real SOUL, until impact.
        var g = _plan.Gap(index);
        if (index < 2)
        {
            var w = _plan.HalfWidth(index);
            _rim.DrawRect(new Rect2(g.X - w, 0, 2 * w, Size.Y), A(Ink, .87f));
            for (int s = -1; s <= 1; s += 2)
            {
                var edge = new Vector2(g.X + s * w, 0);
                Line(_rim, edge, edge + Down * Size.Y, Ivory, 3);
            }
            var q = _plan.Gap(index + 1);
            Ring(_rim, q, 24, Ink, 5);
            Ring(_rim, q, 24, Sea, 3);
            Diamond(_rim, q, 7, Sea);
        }
        else if (_palmsTime < 2 * Accent + .17f)
        {
            _rim.DrawCircle(g, KnowledgePalms.Radius, Ink);
            Ring(_rim, g, KnowledgePalms.Radius, Ivory, 4);
            Ring(_rim, g, KnowledgePalms.Radius + 6, Sea, 2);
        }
        var after = _palmsTime - Accent * 2;
        if (_flash > 0)
        {
            var f = _flash * (index + 1) / 3;
            var grow = (1 - _flash) * 54;
            _rim.DrawRect(new Rect2(Vector2.Zero, Size).Grow(15 + grow), A(Ivory, f), false, 3 + 6 * f);
            for (int i = 0; i < 32; i++)
            {
                var q = Dir(i * 2.4f);
                var p = Mid + q * (261 + grow * 2 + i % 4 * 22);
                Line(_rim, p, p + q * (f * 151), A(Ivory, f * .8f), 3);
            }
        }
        if (after >= 0 && after < .27f)
        {
            var crush = Ease(after / .045f) * Ease((.27f - after) / .17f);
            var y = (Mid.Y + 22) * crush;
            var w = Size.X + 48;
            _rim.DrawRect(new(-24, -24, w, y), Ink);
            _rim.DrawRect(new(-24, Size.Y + 24 - y, w, y), Ink);
            Line(_rim, new(-24, -24 + y), new(Size.X + 24, -24 + y), Ivory, 4);
            Line(_rim, new(-24, Size.Y + 24 - y), new(Size.X + 24, Size.Y + 24 - y), Ivory, 4);
            if (crush > .82f) Light(_rim, Mid, 85, A(Gold, crush));
        }
    }

    private void Cinders()
    {
        // The creature's brain lives below the seated body. Trace it as the
        // shot pulls back, rather than assuming it sits under the hood.
        if (_rig?.Brain is { } brain)
        {
            var f = Ease(_ash * 7) * Ease((1 - _ash) * 6);
            var size = .64f + .62f * _carry;
            Light(_ink, brain, 168 * size, A(new Color("ec541c"), f));
            for (int i = 0; i < 42; i++)
            {
                var q = Mathf.PosMod(_clock * (i % 3 * .33f + 1.1f) + .713f * i, 1);
                var s = Mathf.Sin(i * 2.4f);
                var p = brain + new Vector2(102 * s + Mathf.Sin(_clock * 9 + i) * q * 15, -12 - 134 * q * (1 - .38f * Mathf.Abs(s))) * size;
                var w = (1 - q) * size * (i % 3 == 0 ? 18 : 11);
                // Canvas triangulation degenerates as a spark reaches zero area.
                if (w < 1 || f <= .001f) continue;
                var c = A(i % 2 == 0 ? new Color("ff732b") : Gold, f * (1 - q));
                _ink.DrawColoredPolygon([p + Down * w, p - Right * w, p - Down * w * 3 + Right * w * s, p + Right * w], c);
                Diamond(_ink, p, w, A(Ivory, f * (1 - q)));
                if (q > .54f) Star(_ink, p - Down * 45, 4, A(Gold, f * (1 - q)));
            }
        }
        for (int i = 0; i < 116; i++)
        {
            var u = Mathf.PosMod(i * .317f + _ash * (1.36f + i % 4 * .19f), 1);
            var x = 14 + Mathf.PosMod(73 * i + 19 * Mathf.Sin(7 * u + i), Size.X - 28);
            var p = new Vector2(x, u * Size.Y);
            var color = A(i % 2 == 0 ? Gold : Ivory, .82f * Mathf.Sin(Mathf.Pi * u) * _alpha);
            if (i % 7 == 0) Heart(_ink, p, 17, color, 3 + 11 * u);
            else if (i % 3 == 0)
            {
                _ink.DrawSetTransform(p, i + u * 2);
                Text(_ink, Vector2.Zero, _lines[i % _lines.Count], 15, color, 75);
                _ink.DrawSetTransform(Vector2.Zero);
            }
            else Line(_ink, p, p + new Vector2(2, 9), color, 2);
        }
    }
}
