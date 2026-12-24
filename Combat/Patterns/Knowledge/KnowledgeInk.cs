using Godot;
using BBT_STR.Events;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private static readonly Lazy<Font> Typeface = new(ProphecyTypography.Create);
    private static readonly Color Ink = new("060712"), Ivory = new("fff6cf"), Gold = new("ffc564"),
        Sea = new("58f7ed"), Jade = new("29ce9b"), Berry = new("ff5065"), Plum = new("ec99ff");
    private static readonly Vector2 Right = Vector2.Right, Down = Vector2.Down;

    private static float Sat(float u) => Mathf.Clamp(u, 0, 1);
    private static float Ease(float u) { u = Sat(u); return u * u * (3 - 2 * u); }
    private static Color A(Color c, float a) => new(c, Sat(a) * c.A);
    private static Vector2 Dir(float radians) => Vector2.FromAngle(radians);
    private static void Line(CanvasItem n, Vector2 p, Vector2 q, Color c, float width = 2) =>
        n.DrawLine(p, q, c, width, true);

    private static void Ring(CanvasItem n, Vector2 p, float r, Color c, float width = 1.5f,
        float start = 0, float arc = Mathf.Tau)
    {
        if (r > .1f && arc > .001f && c.A > .002f)
            n.DrawArc(p, r, start, start + arc, Math.Clamp((int)(r * arc * .25f), 12, 144), c, width, true);
    }

    private static void Diamond(CanvasItem n, Vector2 p, float r, Color c)
    {
        n.DrawColoredPolygon([p - Down * r, p + Right * r * .65f, p + Down * r, p - Right * r * .65f], c);
    }

    private static void Light(CanvasItem n, Vector2 p, float r, Color c)
    {
        for (var i = 5; i > 0; i--) n.DrawCircle(p, r * i / 5, A(c, .07f + .024f * (5 - i)));
    }

    private static void Star(CanvasItem n, Vector2 p, float r, Color c)
    {
        Diamond(n, p, r * .44f, c);
        Line(n, p - Down * r, p + Down * r, c, 1.3f);
        Line(n, p - Right * r * .72f, p + Right * r * .72f, c, 1.3f);
    }

    private static void Heart(CanvasItem n, Vector2 p, float size, Color c, float split = 0)
    {
        if (c.A <= .002f) return;
        // Two angular halves keep a ghost distinct from the filled player heart.
        var u = size / 16;
        for (var i = -1; i <= 1; i += 2)
        {
            var a = p + new Vector2(i * split, i * split / 3);
            var x = Right * (u * i);
            var y = Down * u;
            n.DrawPolyline([a - y * 3, a + x * 3 - y * 6, a + x * 6 - y * 6,
                a + x * 8 - y * 4, a + x * 8, a + y * 8], c, Mathf.Max(1.3f, u * 1.7f), true);
        }
    }

    private static void Text(CanvasItem n, Vector2 center, string str, int size, Color color,
        float width = 1500, bool outline = false)
    {
        if (str.Length == 0 || color.A < .005f) return;
        var f = Typeface.Value;
        var w = f.GetStringSize(str, fontSize: size).X;
        if (w > width && w > 0) size = Mathf.Max(10, (int)(size * width / w));
        var baseline = center + Down * ((f.GetAscent(size) - f.GetDescent(size)) * .5f);
        var point = (baseline - Right * width / 2).Round();
        if (outline) n.DrawStringOutline(f, point, str, HorizontalAlignment.Center, width, size, 4, A(Ink, color.A));
        n.DrawString(f, point, str, HorizontalAlignment.Center, width, size, color);
    }

    private static void Rays(CanvasItem n, Vector2 center, float inner, float outer, int count,
        float turn, Color c, int major = 4)
    {
        for (var i = 0; i < count; i++)
        {
            var axis = Dir(turn + i * Mathf.Tau / count);
            Line(n, center + axis * inner, center + axis * (i % major == 0 ? outer : Mathf.Lerp(inner, outer, .32f)),
                c, i % major == 0 ? 2 : 1);
        }
    }

    private void Background()
    {
        if (_disposed) return;
        var screen = Screen;
        _sky.DrawRect(new Rect2(Sight - screen, screen * 2), A(Ink, (.46f + .37f * _carry) * _alpha));
        if (_move == OverloadId) Universe();
        if (_move == PonderId) Margins();
    }

    private void Render()
    {
        if (_disposed) return;
        _ink.DrawRect(new Rect2(Vector2.Zero, Size), A(Ink, .93f));
        _draw?.Invoke();
    }

    private void Edge()
    {
        if (_disposed) return;
        var bounds = new Rect2(Vector2.Zero, Size);
        var trim = _move == OverloadId && _palmsTime > -1 ? Ivory : Gold;
        if (DanmakuTimeStopController.IsActive) trim = Sea;
        _rim.DrawRect(bounds.Grow(7), Ink, false, 12);
        _rim.DrawRect(bounds.Grow(9), A(trim, .8f), false, 2);
        _rim.DrawRect(bounds.Grow(2), trim, false, 3);
        foreach (var corner in new[] { Vector2.Zero, Right * Size.X, Size, Down * Size.Y })
        {
            var x = Right * (corner.X == 0 ? 1 : -1);
            var y = Down * (corner.Y == 0 ? 1 : -1);
            var p = corner - (x + y) * 6;
            Line(_rim, p, p + x * 40, trim, 4);
            Line(_rim, p, p + y * 40, trim, 4);
            Diamond(_rim, p, 12, Ink);
            Diamond(_rim, p, 8, trim);
        }
        if (_move == OverloadId) DrawPressure();
    }

    private void Captions()
    {
        if (_disposed) return;
        if (_hint != null && !DanmakuTimeStopController.IsActive)
        {
            var width = Mathf.Min(920, Typeface.Value.GetStringSize(_hint, fontSize: 32).X + 64);
            var p = new Vector2(Mid.X, Size.Y + 60);
            _type.DrawRect(new Rect2(p - new Vector2(width * .5f, 27), width, 54), A(Ink, .94f));
            Diamond(_type, p - Right * width / 2, 8, Gold);
            Diamond(_type, p + Right * width / 2, 8, Gold);
            Text(_type, p, _hint, 32, Ivory, width - 25);
        }
        if (_move == PonderId) Inquiry();
    }
}
