using Godot;

namespace BBT_STR.Combat;

/// <summary>Battle and the settings preview share the same geometry, labels and input path.</summary>
internal static class TouchPadView
{
    internal static Font ButtonFont => StrControlsTheme.Font;

    internal static string Text(string key) => StrLocalization.Ui("UI.settings.pad." + key, key);
    internal static string Label(TouchAction action) => action switch
    {
        TouchAction.Up => "↑", TouchAction.Down => "↓", TouchAction.Left => "←", TouchAction.Right => "→",
        _ => Text(action.ToString()),
    };

    internal static Rect2 SafeArea(Viewport viewport)
    {
        var area = viewport.GetVisibleRect();
        if (DanmakuTouchControls.Mobile)
        {
            var safe = viewport.GetScreenTransform().AffineInverse() * (Rect2)DisplayServer.GetDisplaySafeArea();
            if (area.Intersects(safe)) area = area.Intersection(safe);
        }
        return area;
    }

    internal static bool Route(DanmakuTouchPad pad, Vector2 origin, InputEvent input)
    {
        if (input.Device == InputEvent.DeviceIdEmulation) return false;
        return input switch
        {
            InputEventScreenTouch touch => touch.Pressed && !touch.Canceled
                ? pad.Press(touch.Index, origin + touch.Position) : pad.Release(touch.Index, touch.Canceled),
            InputEventScreenDrag drag => pad.Drag(drag.Index, origin + drag.Position),
            InputEventMouseButton { ButtonIndex: MouseButton.Left } mouse => mouse.Pressed && !mouse.Canceled
                ? pad.Press(-1, origin + mouse.Position) : pad.Release(-1, mouse.Canceled),
            InputEventMouseMotion mouse => pad.Drag(-1, origin + mouse.Position),
            _ => false,
        };
    }

    // A small stepped disc stays crisp at every layout size. Only draw calls are repeated
    // while a finger moves. The same artwork is used on the layout page and in battle.
    private static readonly Texture2D Base = Disc(59, 7);
    private static readonly Texture2D Thumb = Disc(41, 0);
    private static readonly Texture2D KeyFace = Disc(27, 0);
    private static readonly Color Ink = new("242424"), Shadow = new("383838"), Lit = new("fff86a");

    private static Texture2D Disc(int diameter, int ring)
    {
        using var image = Image.CreateEmpty(diameter, diameter, false, Image.Format.Rgba8);
        var r = diameter / 2f;
        for (int y = 0; y < diameter; y++)
        for (int x = 0; x < diameter; x++)
        {
            var distance = new Vector2(x + 0.5f - r, y + 0.5f - r).Length();
            if (distance > r || ring > 0 && distance < r - ring) continue;
            var shade = ring > 0 || distance < r - 2 ? 1f : distance < r - 1 ? 0.42f : 0.85f;
            image.SetPixel(x, y, new Color(shade, shade, shade));
        }
        return ImageTexture.CreateFromImage(image);
    }

    private static void Stamp(Node2D art, Texture2D texture, Vector2 center, float radius, Color color)
    {
        var side = Mathf.Round(2 * radius);
        art.DrawTextureRect(texture, new Rect2((center - Vector2.One * side / 2).Round(), Vector2.One * side), false, color);
    }

    internal static void Draw(Node2D art, DanmakuTouchPad pad, TouchButton? selected = null)
    {
        var layout = pad.Layout;
        if (layout.Scale <= 0) return;
        var radius = layout.StickRadius;
        var center = layout.Stick;
        Stamp(art, Base, center, radius, pad.StickDown ? Colors.White : new Color("686868dd"));
        var thumb = center + pad.ThumbOffset.LimitLength(radius * 0.43f);
        Stamp(art, Thumb, thumb, radius * 0.67f, pad.StickDown ? Lit : new Color("b0b0b0e6"));
        foreach (var key in layout.Scheme.Buttons)
            DrawKey(art, layout, key, pad.Lit(key));
        if (selected != null)
            Stamp(art, Base, layout.Center(selected), layout.Radius(selected) * 1.18f,
                layout.Fits(selected) ? Colors.White : new Color("ff5151"));
    }

    private static void DrawKey(Node2D art, TouchLayout layout, TouchButton key, bool down)
    {
        var radius = layout.Radius(key);
        var center = layout.Center(key);
        var travel = Mathf.Round(radius * 0.14f);
        Stamp(art, KeyFace, center + Vector2.Down * travel, radius, Shadow);
        if (down) center.Y += travel;
        Stamp(art, KeyFace, center, radius, down ? new Color("777777") : new Color("adadadeb"));

        // Letters denote touch actions and never dispatch a physical key.
        var glyph = key.Macro ? "" : key.Action switch
        {
            TouchAction.Jump or TouchAction.Shoot or TouchAction.Charge or TouchAction.Switch or TouchAction.Stop => "Z",
            TouchAction.Grab or TouchAction.Slow => "X",
            TouchAction.Dash => "C",
            _ => "",
        };
        var font = ButtonFont;
        var color = down ? Lit : Ink;
        if (glyph != "")
        {
            var big = Mathf.RoundToInt(radius * 1.34f);
            var origin = center + new Vector2(-radius, radius * 0.15f);
            art.DrawString(font, origin.Round(), glyph, HorizontalAlignment.Center, radius * 2, big, color);
            art.DrawString(font, (origin + Vector2.Right * radius * 0.035f).Round(), glyph,
                HorizontalAlignment.Center, radius * 2, big, color);
        }

        var label = key.Macro ? key.Name : Label(key.Action);
        var size = Math.Max(1, (int)(radius * (glyph != "" ? 0.41f : 0.75f)));
        var width = font.GetStringSize(label, fontSize: size).X;
        string? second = null;
        if (key.Macro && width > radius * 3.4f)
        {
            var starts = System.Globalization.StringInfo.ParseCombiningCharacters(label);
            if (starts.Length > 1)
            {
                var split = starts[(starts.Length + 1) / 2];
                second = label[split..];
                label = label[..split];
                width = Math.Max(font.GetStringSize(label, fontSize: size).X, font.GetStringSize(second, fontSize: size).X);
            }
        }
        var limit = radius * (glyph != "" ? 1.32f : second == null ? 1.72f : 1.52f);
        if (width > limit) size = Math.Max(1, (int)(size * limit / width));
        var baseline = (font.GetAscent(size) - font.GetDescent(size)) * 0.5f;
        var gap = second == null ? 0 : size * 0.56f;
        if (glyph != "") center.Y += radius * 0.47f;
        art.DrawString(font, (center + new Vector2(-radius, baseline - gap)).Round(), label,
            HorizontalAlignment.Center, 2 * radius, size, color);
        if (second != null)
            art.DrawString(font, center + new Vector2(-radius, baseline + gap), second,
                HorizontalAlignment.Center, 2 * radius, size, color);
    }
}
