using Godot;

namespace BBT_STR.Combat;

internal sealed partial class CyanView
{
    private const float Beat = 0.07f;

    private sealed class StrikeFx(CyanCutMessage cut)
    {
        private float _age;
        private int _sounded;
        private readonly int _last = cut.Path[^1].Level;

        internal void Advance(float dt)
        {
            _age += dt;
            while (_sounded < _last && _age >= (_sounded + 1) * Beat)
            {
                _sounded++;
                DanmakuTimeStopSounds.Hit(_sounded, _sounded == _last && cut.Path.Length == CyanChain.Limit);
            }
        }

        internal void Draw(CyanView view, float thaw)
        {
            var hits = cut.Path;
            var art = view._art;
            var root = hits[0].Target.Center;
            var dir = hits.Length > 1 ? (hits[1].Target.Center - root).Normalized() : cut.Direction;
            if (_age < 0.19f)
            {
                var t = _age / 0.19f;
                view.Glow(root, 49, new Color(Ice, (1 - t) * 0.56f));
                var cross = dir.Rotated(0.47f);
                var from = root - cross * (44 * (1 - t));
                var to = root + cross * (18 + Ease(t) * 42);
                view.Glint(from, to, 1 - t, 1.5f);
                var angle = dir.Angle() - 1.72f;
                art.DrawArc(cut.Origin, root.DistanceTo(cut.Origin) + 7, angle + t * 2.6f, angle + 3.25f,
                    28, new Color(Ice, 1 - t), 5 * (1 - t), true);
            }

            for (var i = 1; i < hits.Length; i++)
            {
                var hit = hits[i];
                var p = hit.Target.Center;
                var from = hits[hit.Parent].Target.Center;
                var elapsed = _age - Beat * hit.Level;
                if (elapsed < 0)
                {
                    art.DrawCircle(p, 7, new Color("a5fff6"));
                    art.DrawCircle(p - Vector2.One, 4, Colors.White);
                }
                if (elapsed < -Beat || elapsed > 0.28f) continue;
                var u = Mathf.Clamp(1 + elapsed / Beat, 0, 1);
                var end = from.Lerp(p, i == 1 ? u * u : Ease(u));
                var intensity = 1 - Mathf.Max(0, elapsed) / 0.28f;
                view.Glint(from, end, intensity, i == 1 ? 1.15f : 0.8f);
                if (elapsed >= 0) continue;
                if (i == 1)
                {
                    view.Glow(end, 29, new Color(Ice, 0.7f));
                    for (var s = 1; s <= 5; s++)
                    {
                        var head = end.Lerp(from, s * 0.15f);
                        art.DrawCircle(head, 8 - s, new Color(Ice, 0.66f - 0.1f * s));
                    }
                    art.DrawCircle(end, 9, Ice);
                    art.DrawCircle(end, 6, Colors.White);
                }
                else art.DrawCircle(end, 3.4f, Snow);
            }

            for (var i = 0; i < hits.Length; i++)
            {
                var hit = hits[i];
                var elapsed = _age - Beat * hit.Level;
                if (i == 0 && hits.Length > 1) elapsed -= Beat;
                if (elapsed < 0) continue;
                var p = i == 0 && hits.Length > 1 ? hits[1].Target.Center : hit.Target.Center;
                var v = i == 0 ? dir : (p - hits[hit.Parent].Target.Center).Normalized();
                if (elapsed < 0.24f && (i > 0 || hits.Length == 1))
                    view.Burst(p, v, elapsed / 0.24f, i == 1 || hits.Length == 1);
                view.Shards(p, i, elapsed, Mathf.Min(elapsed, thaw));
            }

            var finish = (_age - _last * Beat) / 0.28f;
            if (hits.Length == CyanChain.Limit && finish is >= 0 and < 1)
            {
                var fade = (1 - finish) * (1 - finish);
                var margin = 10 + Ease(finish) * 15;
                art.DrawRect(new Rect2(Vector2.Zero, view._size).Grow(margin),
                    new Color(Ice, 0.8f * fade), false, 2 + 2 * fade);
                var last = hits[^1].Target.Center;
                view.Glow(last, 76, new Color(Ice, fade * 0.64f));
                view.Star(last, 13 + 23 * fade, fade);
            }
        }
    }

    private void Glint(Vector2 a, Vector2 b, float fade, float width)
    {
        var space = b - a;
        if (space.LengthSquared() < 1 || fade < 0.01f) return;
        var middle = a.Lerp(b, 0.43f);
        var n = space.Normalized().Orthogonal() * width * fade;
        _art.DrawLine(a, b, new Color(Sea, 0.25f * fade), 14 * fade * width, true);
        _art.DrawColoredPolygon([a, middle + n * 6, b, middle - n * 6], new Color(Ice, 0.82f * fade));
        _art.DrawColoredPolygon([a - space * 0.1f, middle + n * 2.6f, b + space * 0.16f, middle - n * 2.6f],
            new Color(Snow, fade));
    }

    private void Burst(Vector2 p, Vector2 v, float t, bool large)
    {
        var fade = 1 - t;
        var r = (large ? 37 : 25) * Ease(t);
        Glow(p, large ? 54 : 42, new Color(Ice, fade * fade * 0.78f));
        _art.DrawArc(p, 3 + r, 0, Mathf.Tau, 32, new Color(Ice, fade * fade), 1 + fade * 3, true);
        _art.DrawCircle(p, 12 * fade, new Color(Snow, fade * fade));
        v = v.Rotated(-0.71f);
        var length = r * fade * 1.95f;
        Glint(p - v * length, p + v * length, fade, 0.64f);
        Star(p, 22 * fade, fade);
    }

    private void Star(Vector2 p, float size, float alpha)
    {
        if (size < 1 || alpha < 0.01f) return;
        for (var i = 0; i < 4; i++)
        {
            var v = Vector2.FromAngle(i * Mathf.Pi / 2);
            var h = v.Orthogonal() * size * 0.14f;
            _art.DrawColoredPolygon([p + h, p + v * size, p - h], new Color(Snow, alpha));
        }
    }

    // Each shard follows an outward impulse to a definite position in stopped time.
    // Only gravity advances after release, including for hits still in flight.
    private void Shards(Vector2 p, int index, float age, float thaw)
    {
        var fall = Mathf.Max(0, thaw);
        if (fall > 0.48f) return;
        var scatter = Ease(Mathf.Min(age / 0.14f, 1));
        var alpha = (0.78f + 0.22f * (1 - scatter)) * (1 - fall / 0.48f);
        for (var i = 0; i < 6; i++)
        {
            var n = index * 103 + i * 37;
            var dir = Vector2.FromAngle(i * Mathf.Tau / 6 + (n % 17) * 0.29f);
            var center = p + dir * ((10 + n % 19) * scatter + 22 * fall)
                + Vector2.Down * (440 * fall * fall + (n % 31) * fall);
            if (center.Y > _size.Y + 12) continue;
            var longSide = dir.Rotated((n % 7) * 0.5f + 6 * fall) * (3.0f + (n % 5) * 0.84f);
            var side = longSide.Orthogonal() * 0.49f;
            _art.DrawColoredPolygon([center + longSide, center - longSide + side, center - side],
                new Color(i % 3 == 0 ? Snow : i % 2 == 0 ? Sea : Ice, alpha));
            if (n % 5 == 0) Star(center, 3.8f, alpha);
        }
    }

    private void DrawCount(int count)
    {
        if (count <= 0) return;
        var preview = _path.Length != 0;
        var peak = count == CyanChain.Limit;
        var fade = preview ? 1 : Mathf.Min(1, _pop * 7);
        var snap = preview ? 0 : Mathf.Max(0, _pop - 0.46f) * 5;
        var mid = new Vector2(_size.X / 2, -46 - 8 * snap);
        var font = Type.Value;
        var caption = "CHAIN × " + count;
        const int size = 32;
        var width = font.GetStringSize(caption, fontSize: size).X;
        var anchor = (mid + new Vector2(-width / 2, (font.GetAscent(size) - font.GetDescent(size)) / 2)).Round();
        var tint = new Color(peak ? Snow : Ice, fade);
        _art.DrawStringOutline(font, anchor, caption, fontSize: size, size: 6, modulate: new Color(Night, fade));
        _art.DrawString(font, anchor, caption, fontSize: size, modulate: tint);
        for (var i = -1; i <= 1; i += 2)
        {
            var p = mid + new Vector2(i * (width / 2 + 17), 0);
            _art.DrawLine(p, p + Vector2.Right * i * (peak ? 44 : 22), new Color(Ice, 0.8f * fade), 2);
            if (peak) Star(p, 8 + Mathf.Sin(_age * 11) * 2, fade);
            else _art.DrawCircle(p, 3, tint);
        }
    }
}
