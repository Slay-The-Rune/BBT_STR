using Godot;

namespace BBT_STR.Combat;

/// <summary>Battle and the settings preview share the same geometry, labels and input path.</summary>
internal static class TouchPadView
{
    private static string? _fontLanguage;
    private static Font? _font;

    internal static Font ButtonFont
    {
        get
        {
            var language = MegaCrit.Sts2.Core.Localization.LocManager.Instance?.Language;
            if (_font == null || language != _fontLanguage)
            {
                _fontLanguage = language;
                _font = Achievements.StrAchievementVisuals.UiFont(
                    MegaCrit.Sts2.Core.Localization.Fonts.FontType.Bold, 32) ?? ThemeDB.FallbackFont;
            }
            return _font;
        }
    }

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

    private static readonly Vector2[] Directions = [Vector2.Up, Vector2.Right, Vector2.Down, Vector2.Left];
    private static readonly Color Ink = new("080b19bc"), Rim = new("fff9ebba"), Light = new("fff9ebf0");

    // A placement guide, not a second combat simulation. The heart indicates current input direction.
    internal static void DrawReference(Node2D art, DanmakuTouchPad pad)
    {
        var area = pad.Layout.Area;
        var scale = pad.Layout.Scale;
        if (scale <= 0) return;
        var center = area.GetCenter() + Vector2.Up * (30 * scale);
        var half = DanmakuArena.ArenaSize * scale / 2;
        var box = new Rect2(center - Vector2.One * half, Vector2.One * half * 2);
        art.DrawRect(box, new Color("070f1b"));
        art.DrawRect(box, new Color("294259"), false, 3 * scale);
        var color = new Color(pad.Layout.Scheme.Mode switch
        {
            TouchMode.Blue => "689bff", TouchMode.Green => "62dd94", TouchMode.Purple => "c388fa",
            TouchMode.Yellow => "ffdf68", TouchMode.Orange => "ff974e", TouchMode.Cyan => "64e9ec",
            _ => "ff5265",
        });
        foreach (var sx in new[] { -1, 1 })
        foreach (var sy in new[] { -1, 1 })
        {
            var corner = center + new Vector2(sx, sy) * half;
            art.DrawLine(corner, corner - new Vector2(sx, 0) * (32 * scale), color, 5 * scale);
            art.DrawLine(corner, corner - new Vector2(0, sy) * (32 * scale), color, 5 * scale);
        }
        var direction = pad.Direction;
        if (pad.IsDown(TouchAction.Up)) direction.Y -= 1;
        if (pad.IsDown(TouchAction.Down)) direction.Y += 1;
        if (pad.IsDown(TouchAction.Left)) direction.X -= 1;
        if (pad.IsDown(TouchAction.Right)) direction.X += 1;
        center += direction.Normalized() * (half * 0.63f);
        var pixel = 6 * scale;
        ReadOnlySpan<int> heart = [0b01100110, 0b11111111, 0b11111111, 0b01111110, 0b00111100, 0b00011000];
        for (var y = 0; y < heart.Length; y++)
        for (var x = 0; x < 8; x++)
            if ((heart[y] & (1 << x)) != 0)
                art.DrawRect(new Rect2(center + new Vector2(x - 4, y - 3) * pixel, Vector2.One * (pixel + 0.5f)), color);
    }

    internal static void Draw(Node2D art, DanmakuTouchPad pad, TouchButton? selected = null)
    {
        var layout = pad.Layout;
        if (layout.Scale <= 0) return;
        var center = layout.Stick;
        var radius = layout.StickRadius;
        var s = radius / 132;
        art.DrawCircle(center, radius, Ink, antialiased: true);
        art.DrawCircle(center, radius, pad.StickDown ? Light : Rim, false, 5 * s, true);
        foreach (var axis in Directions)
        {
            var tip = center + axis * (radius - 16 * s);
            var tail = tip - axis * (18 * s);
            var side = axis.Orthogonal() * (18 * s);
            art.DrawColoredPolygon([tip, tail + side, tail - side],
                pad.Direction.Dot(axis) > 0 ? Colors.Gold : Rim);
        }
        var thumb = center + pad.ThumbOffset;
        art.DrawCircle(thumb, 56 * s, pad.StickDown ? Light : Rim, antialiased: true);
        art.DrawCircle(thumb, 46 * s, Ink, false, 4 * s, true);
        foreach (var key in layout.Scheme.Buttons)
            DrawKey(art, layout, key, pad.Lit(key));
        if (selected != null)
            art.DrawCircle(layout.Center(selected), layout.Radius(selected) + 9 * layout.Scale,
                layout.Fits(selected) ? new Color("68f3ce") : new Color("ff5151"), false, 5 * layout.Scale, true);
    }

    private static void DrawKey(Node2D art, TouchLayout layout, TouchButton key, bool down)
    {
        var accent = key.Macro ? new Color("91fbc2") : key.Action switch
        {
            TouchAction.Jump or TouchAction.Shoot or TouchAction.Charge => new Color("ffdf68"),
            TouchAction.Grab or TouchAction.Slow => new Color("73eaff"),
            TouchAction.Dash or TouchAction.Stop or TouchAction.Switch => new Color("ff9bc8"),
            _ => Colors.White,
        };
        var center = layout.Center(key);
        var radius = layout.Radius(key);
        art.DrawCircle(center, radius, down ? accent : Ink, antialiased: true);
        art.DrawCircle(center, radius, down ? Colors.White : Rim, false, radius * (down ? 0.105f : 0.064f), true);
        if (key.Macro)
            art.DrawArc(center, radius * 0.86f, -2.25f, -0.89f, 18, down ? Ink : accent, radius * 0.065f, true);

        var font = TouchPadView.ButtonFont;
        var label = key.Macro ? key.Name : Label(key.Action);
        var size = Math.Max(1, (int)(radius * 0.65f));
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
        var limit = radius * (second == null ? 1.72f : 1.52f);
        if (width > limit) size = Math.Max(1, (int)(size * limit / width));
        var baseline = (font.GetAscent(size) - font.GetDescent(size)) * 0.5f;
        var gap = second == null ? 0 : size * 0.56f;
        art.DrawString(font, center + new Vector2(-radius, baseline - gap), label,
            HorizontalAlignment.Center, 2 * radius, size, down ? Colors.Black : accent);
        if (second != null)
            art.DrawString(font, center + new Vector2(-radius, baseline + gap), second,
                HorizontalAlignment.Center, 2 * radius, size, down ? Colors.Black : accent);
    }
}
