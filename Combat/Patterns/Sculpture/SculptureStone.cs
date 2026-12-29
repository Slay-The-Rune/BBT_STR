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
    private static void Text(CanvasItem layer, Vector2 at, string s, int size, Color tone, float width = 400) =>
        KnowledgeStage.Text(layer, at, s, size, tone, width, true);

    private void DrawWorkshop()
    {
        if (_disposed || _spread <= .001f) return;
        _back.Modulate = new Color(1, 1, 1, _opacity);
        if (_merge < .999f) Panel(Mid + Other, true, Impact(.71f));
        Panel(Mid, false, Impact(.48f));
        if (_rules == null || _beat == Beat.Entry) return;
        if (_beat is Beat.Gather or Beat.Strike or Beat.Exit) return;
        var left = Stone + Y * Drop(.48f);
        var right = Stone + Other + Y * Drop(.71f);
        if (_merge < .999f)
        {
            Marble(right, _sample, true, _merge > .5f ? 2 * (1 - _merge) : 1);
            Marble(left, _cuts, false, 1);
        }
        else if (_beat == Beat.Burst) Marble(left, _cuts, false, 1);
        else Marble(Stone, _cuts & _sample, false, 1, compare: true);
        if (_beat == Beat.Fall)
        {
            Landing(Mid, .48f);
            Landing(Mid + Other, .71f);
        }
        if (_beat == Beat.Carve && _arena.LocalSoul is { } local && Present(local))
        {
            int i = CellAt(local.GetHitbox().GetCenter());
            if (i >= 0)
            {
                Cursor(CellCenter(i), Aqua);
                Cursor(CellCenter(i) + Other, Gold);
            }
        }
    }

    private float Drop(float hit)
    {
        if (_beat != Beat.Fall) return 0;
        float fall = Sat((_elapsed - hit + .48f) / .48f);
        return (fall * fall - 1) * 870 + Impact(hit);
    }

    private float Impact(float hit)
    {
        if (_beat != Beat.Fall) return 0;
        float t = Sat((_elapsed - hit) / .31f);
        return 22 * Mathf.Sin(4 * Mathf.Pi * t) * (1 - t) * (1 - t);
    }

    private void Panel(Vector2 center, bool model, float shock)
    {
        var c = _back;
        var trim = model ? Gold : Aqua;
        float scale = Mathf.Max(.001f, _spread);
        c.DrawSetTransform(center + Y * shock, 0, new Vector2(scale, scale * scale));
        Box(c, Y * 6, 496, 498, Ink);
        Box(c, Vector2.Zero, 484, 484, trim.Darkened(.38f));
        Box(c, Vector2.Zero, 480, 480, trim);
        Box(c, Vector2.Zero, 468, 468, Ink);
        Box(c, Vector2.Zero, 460, 460, new Color("060913"));
        for (int i = 0; i < 4; i++)
        {
            var p = new Vector2(i % 2 == 0 ? -236 : 236, i < 2 ? -236 : 236);
            Box(c, p, 22, 22, Ink);
            Box(c, p, 16, 16, trim);
            Box(c, p, 8, 8, Ink);
            Box(c, p, 4, 4, Cream);
        }
        for (int i = 0; i < 3; i++)
        {
            float w = 418 + 8 * i;
            Box(c, Y * (184 + 6 * i), w, 6, i switch { 0 => trim.Darkened(.52f), 1 => Pewter.Darkened(.52f), _ => Ink });
        }
        if (_merge == 0)
        {
            Box(c, -Y * 236, 164, 40, Ink);
            Box(c, -Y * 236, 156, 34, trim.Darkened(.77f));
            Text(c, -Y * 237, Ui(model ? "model" : "work"), 23, trim, 145);
        }
        c.DrawSetTransform(Vector2.Zero);
    }

    // Extrude the exposed right and top faces. The chisel removes a whole
    // column through the block, so openings have depth as well as a silhouette.
    private void Marble(Vector2 at, StoneCuts holes, bool model, float alpha, bool compare = false)
    {
        if (alpha < .01f) return;
        int n = _rules.Side, w = CellWidth;
        var corner = (at - FaceSize / 2).Round();
        var c = _back;
        var light = model ? new Color("f5d490") : new Color("cedbea");
        var shade = model ? new Color("87655d") : new Color("596885");
        var edge = new Vector2(1, -1) * Mathf.Min(17, w * .42f);
        // Draw the far facets first, then the polished front faces.
        for (int y = 0; y < n; y++)
        for (int x = n - 1; x >= 0; x--)
        {
            int i = x + n * y;
            if (holes.Has(i)) continue;
            var a = corner + new Vector2(x, y) * w;
            var b = a + X * w;
            var d = b + Y * w;
            if (y == 0 || holes.Has(i - n))
                c.DrawColoredPolygon([a, a + edge, b + edge, b], Fade(light.Lightened(.31f), alpha));
            if (x == n - 1 || holes.Has(i + 1))
                c.DrawColoredPolygon([b, b + edge, d + edge, d], Fade(shade, alpha));
        }
        for (int i = 0; i < n * n; i++)
        {
            if (holes.Has(i)) continue;
            int x = i % n, y = i / n;
            var a = corner + new Vector2(x, y) * w;
            var b = a + Vector2.One * w;
            var top = y == 0 || holes.Has(i - n);
            var bottom = y == n - 1 || holes.Has(i + n);
            var left = x == 0 || holes.Has(i - 1);
            var right = x == n - 1 || holes.Has(i + 1);
            float speck = Noise(i * 19);
            var baseColor = light.Lerp(shade, .10f + .27f * y / n + .11f * x / n + .11f * speck);
            if (compare)
                baseColor = _sample.Has(i) ? Red : _cuts.Has(i) ? new Color("855074") : Aqua.Lerp(Cream, .48f);
            c.DrawRect(new Rect2(a, Vector2.One * w), Fade(baseColor, alpha));
            if (top) c.DrawRect(new Rect2(a, new Vector2(w, 3)), Fade(Cream, alpha));
            if (left) c.DrawRect(new Rect2(a, new Vector2(3, w)), Fade(light.Lightened(.38f), alpha));
            if (bottom) c.DrawRect(new Rect2(a.X, b.Y - 4, w, 4), Fade(shade.Darkened(.25f), alpha));
            if (right) c.DrawRect(new Rect2(b.X - 3, a.Y, 3, w), Fade(shade, alpha));
            if (_beat <= Beat.Wait)
                c.DrawRect(new Rect2(a, Vector2.One * w), Fade(shade, alpha * .4f), false, 1);
            var fleck = a + new Vector2(.18f + .51f * speck, .23f + .48f * Noise(i * 13)) * w;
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
        var box = new Rect2(at - Vector2.One * (CellWidth * .5f), Vector2.One * CellWidth);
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
