using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class SculptureStage
{
    private static readonly Color Ink = new("111220"), Cream = new("fff6d7"), Gold = new("ffcf63"),
        Aqua = new("75efdf"), Red = new("ff675c"), Pewter = new("838ba8");
    private static readonly Vector2 X = Vector2.Right, Y = Vector2.Down;
    private static Color Fade(Color c, float u) => new(c, Sat(u) * c.A);
    private static float Noise(int n) => ((n * 137 + 51) % 311) / 311f;
    private static void Box(CanvasItem layer, Vector2 center, float w, float h, Color color) =>
        layer.DrawRect(new Rect2((center - new Vector2(w, h) * .5f).Round(), new Vector2(w, h)), color);
    private static readonly Lazy<Font> Typeface = new(Events.ProphecyTypography.Create);
    private static readonly Color Outline = new("060712");
    private static void Text(CanvasItem layer, Vector2 at, string s, int size, Color tone, float width = 400)
    {
        if (tone.A < .002f || string.IsNullOrEmpty(s)) return;
        var font = Typeface.Value;
        var measured = font.GetStringSize(s, fontSize: size).X;
        if (measured > width) size = Mathf.Max(9, (int)(size * width / measured));
        var p = (at + Y * ((font.GetAscent(size) - font.GetDescent(size)) * .5f) - X * width / 2).Round();
        layer.DrawStringOutline(font, p, s, HorizontalAlignment.Center, width, size, 4, Fade(Outline, tone.A));
        layer.DrawString(font, p, s, HorizontalAlignment.Center, width, size, tone);
    }

    private void DrawWorkshop()
    {
        if (_disposed || _rules == null || _beat is Beat.Entry or Beat.Gather or Beat.Strike or Beat.Exit or Beat.Burst) return;
        if (_merge == 0)
        {
            Text(_back, Mid - Y * 211, Ui("work"), 22, Aqua, 180);
            Text(_back, Mid + Other - Y * 211, Ui("model"), 22, Gold, 180);
        }
        var left = Stone + Y * Drop(.48f);
        var right = Stone + Other + Y * Drop(.71f);
        if (_merge < .999f)
        {
            Marble(right, _sample, true, _merge > .5f ? 2 * (1 - _merge) : 1);
            Marble(left, _cuts, false, 1);
        }
        else Marble(Stone, _cuts & _sample, false, 1, compare: true);
        if (_beat == Beat.Fall)
        {
            Landing(Mid, .48f);
            Landing(Mid + Other, .71f);
        }
        if (_beat == Beat.Carve && _arena.LocalSoul is { } local && Present(local))
        {
            Text(_back, SubmitArea.GetCenter(), Ui("submit"), 23, Colors.White, SubmitArea.Size.X - 8);
            int i = CellAt(local.GetHitbox().GetCenter());
            if (i >= 0)
            {
                Cursor(CellCenter(i), Aqua);
                if (_rules.ShowModelCursor) Cursor(CellCenter(i) + Other, Gold);
            }
        }
    }

    private float Drop(float hit)
    {
        if (_beat != Beat.Fall) return 0;
        float fall = Sat((_elapsed - hit + .48f) / .48f);
        return (fall * fall - 1) * 870 + Impact(hit) - Impact(.48f);
    }

    private float Impact(float hit)
    {
        if (_beat != Beat.Fall) return 0;
        float t = Sat((_elapsed - hit) / .31f);
        return 22 * Mathf.Sin(4 * Mathf.Pi * t) * (1 - t) * (1 - t);
    }

    // Extrude the exposed right and top faces. The chisel removes a whole
    // column through the block, so openings have depth as well as a silhouette.
    private void Marble(Vector2 at, StoneCuts holes, bool model, float alpha, bool compare = false)
    {
        if (alpha < .01f) return;
        int n = _rules.Columns;
        var cell = CellSize;
        float w = cell.X, h = cell.Y;
        var corner = (at - FaceSize / 2).Round();
        var c = _back;
        var light = model ? new Color("f5d490") : new Color("cedbea");
        var shade = model ? new Color("87655d") : new Color("596885");
        var edge = new Vector2(1, -1) * Mathf.Min(17, w * .42f);
        // Draw the far facets first, then the polished front faces.
        for (int y = 0; y < _rules.Rows; y++)
        for (int x = n - 1; x >= 0; x--)
        {
            int i = x + n * y;
            if (holes.Has(i)) continue;
            var a = corner + new Vector2(x, y) * cell;
            var b = a + X * w;
            var d = b + Y * h;
            if (y == 0 || holes.Has(i - n))
                c.DrawColoredPolygon([a, a + edge, b + edge, b], Fade(light.Lightened(.31f), alpha));
            if (x == n - 1 || holes.Has(i + 1))
                c.DrawColoredPolygon([b, b + edge, d + edge, d], Fade(shade, alpha));
        }
        for (int i = 0; i < _rules.CellCount; i++)
        {
            if (holes.Has(i)) continue;
            int x = i % n, y = i / n;
            var a = corner + new Vector2(x, y) * cell;
            var b = a + cell;
            var top = y == 0 || holes.Has(i - n);
            var bottom = y == _rules.Rows - 1 || holes.Has(i + n);
            var left = x == 0 || holes.Has(i - 1);
            var right = x == n - 1 || holes.Has(i + 1);
            float speck = Noise(i * 19);
            var baseColor = light.Lerp(shade, .10f + .27f * y / _rules.Rows + .11f * x / n + .11f * speck);
            if (compare)
                baseColor = _sample.Has(i) ? Red : _cuts.Has(i) ? new Color("855074") : Aqua.Lerp(Cream, .48f);
            c.DrawRect(new Rect2(a, cell), Fade(baseColor, alpha));
            if (top) c.DrawRect(new Rect2(a, new Vector2(w, 3)), Fade(Cream, alpha));
            if (left) c.DrawRect(new Rect2(a, new Vector2(3, h)), Fade(light.Lightened(.38f), alpha));
            if (bottom) c.DrawRect(new Rect2(a.X, b.Y - 4, w, 4), Fade(shade.Darkened(.25f), alpha));
            if (right) c.DrawRect(new Rect2(b.X - 3, a.Y, 3, h), Fade(shade, alpha));
            if (_beat <= Beat.Wait)
                c.DrawRect(new Rect2(a, cell), Fade(shade, alpha * .4f), false, 1);
            var fleck = a + new Vector2(.18f + .51f * speck, .23f + .48f * Noise(i * 13)) * cell;
            Box(c, fleck, 3 + Mathf.Floor(speck * 6), 2, Fade(shade, .38f * alpha));
            Box(c, fleck + new Vector2(3, -2), 4, 2, Fade(Cream, .6f * alpha));
            if (compare && _cuts.Has(i))
            {
                c.DrawLine(a + Vector2.One * 5, b - Vector2.One * 5, Cream, 2);
                c.DrawLine(new Vector2(a.X + 5, b.Y - 5), new Vector2(b.X - 5, a.Y + 5), Cream, 2);
            }
        }
    }

    private void Cursor(Vector2 at, Color color)
    {
        var box = new Rect2(at - CellSize * .5f, CellSize);
        _back.DrawRect(box, Ink, false, 6);
        _back.DrawRect(box, color, false, 3);
    }

    private void Landing(Vector2 at, float hit)
    {
        var t = (_elapsed - hit) / .34f;
        if (t <= 0 || t >= 1) return;
        for (int i = 0; i < 26; i++)
        {
            int sign = i % 2 == 0 ? -1 : 1;
            var p = at + new Vector2(sign * (102 + 84 * Noise(i) + 108 * t), 183 - Mathf.Sin(t * Mathf.Pi) * 84 * Noise(i * 9));
            Box(_back, p, 26 * (1 - t) + 5, 6 + 12 * Noise(i), Fade(Cream, 1 - t));
        }
    }
}
