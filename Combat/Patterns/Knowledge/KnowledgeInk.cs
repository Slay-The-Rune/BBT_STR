using Godot;
using BBT_STR.Events;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    internal static readonly Lazy<Font> Typeface = new(ProphecyTypography.Create);
    private static readonly Color Ink = new("060712"), Ivory = new("fff6cf"), Gold = new("ffc564"),
        Sea = new("58f7ed"), Jade = new("29ce9b"), Berry = new("ff5065"), Plum = new("ec99ff");
    private static readonly Vector2 Right = Vector2.Right, Down = Vector2.Down;

    private static float Sat(float u) => Mathf.Clamp(u, 0, 1);
    private static float Ease(float u) { u = Sat(u); return u * u * (3 - 2 * u); }
    private static Color A(Color c, float a) => new(c, Sat(a) * c.A);
    private static Vector2 Dir(float radians) => Vector2.FromAngle(radians);
    private static void Line(CanvasItem n, Vector2 p, Vector2 q, Color c, float width = 2) =>
        n.DrawLine(p, q, c, width, true);

    private static void Diamond(CanvasItem n, Vector2 p, float r, Color c)
    {
        n.DrawColoredPolygon([p - Down * r, p + Right * r * .65f, p + Down * r, p - Right * r * .65f], c);
    }

    private static readonly Lazy<GradientTexture2D> Glow = new(() => new GradientTexture2D
    {
        Width = 384,
        Height = 384,
        Fill = GradientTexture2D.FillEnum.Radial,
        FillFrom = Vector2.One * .5f,
        FillTo = new Vector2(1, .5f),
        Gradient = new Gradient
        {
            Offsets = [0, .24f, .57f, 1f],
            Colors = [new(1, 1, 1, .65f), new(1, 1, 1, .39f), new(1, 1, 1, .12f), new(1, 1, 1, 0)]
        }
    });

    private static void Light(CanvasItem n, Vector2 p, float r, Color c)
    {
        if (c.A > .002f && r > .01f)
            n.DrawTextureRect(Glow.Value, new Rect2(p - Vector2.One * r, Vector2.One * r * 2), false, c);
    }

    private static void Star(CanvasItem n, Vector2 p, float r, Color c)
    {
        if (r < .25f || c.A < .003f) return;
        // A subpixel diamond far from the origin can lose its signed area
        // in the renderer. The two strokes already cover its whole centre.
        if (r * .44f >= 1f) Diamond(n, p, r * .44f, c);
        Line(n, p - Down * r, p + Down * r, c, 1.3f);
        Line(n, p - Right * r * .72f, p + Right * r * .72f, c, 1.3f);
    }

    internal static void Text(CanvasItem n, Vector2 center, string text, int size, Color color, float maxWidth = 160, bool shadow = false)
    {
        if (color.A < .002f || string.IsNullOrEmpty(text)) return;
        var f = Typeface.Value;
        var width = f.GetStringSize(text, fontSize: size).X;
        if (width > maxWidth) size = Mathf.Max(9, (int)(size * maxWidth / width));
        var p = (center + Down * ((f.GetAscent(size) - f.GetDescent(size)) * .5f) - Right * maxWidth / 2).Round();
        if (shadow) n.DrawStringOutline(f, p, text, HorizontalAlignment.Center, maxWidth, size, 4, A(Ink, color.A));
        n.DrawString(f, p, text, HorizontalAlignment.Center, maxWidth, size, color);
    }
    private void DrawInk()
    {
        if (_disposed) return;
        if (_move == WhipId) Coil(_ink, false);
        if (_move == OverloadId) PressureShape();
        if (_move == PonderId && _wildfire != null && DisplayServer.GetName() != "headless")
            DrawWildfire(_ink, _wildfire, _wildfireTime);
    }

    private void DrawFront()
    {
        if (_disposed) return;
        if (_move == WhipId) Coil(_front, true);
        if (_move == GiftId) { Scatter(); FoldLight(); }
        if (_move == OverloadId && _vision != Vision.Entry && _prayer != null) DrawPrelude(_front, _prayer);
    }
}
