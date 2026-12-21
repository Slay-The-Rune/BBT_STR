using Godot;

namespace BBT_STR.Combat;

/// <summary>Local theme for the settings entry, controls panel and binding keyboard.</summary>
internal static class StrControlsTheme
{
    internal static Font Font { get; } = LoadFont();

    private static Font LoadFont()
    {
        const string path = "res://BBT_STR/fonts/Unifont/unifont-18.0.02.otf";
        if (GD.Load<FontFile>(path) is not { } source) return ThemeDB.FallbackFont;
        var font = (FontFile)source.Duplicate();
        font.Antialiasing = TextServer.FontAntialiasing.None;
        font.Hinting = TextServer.Hinting.None;
        font.SubpixelPositioning = TextServer.SubpixelPositioning.Disabled;
        font.Oversampling = 1;
        font.FixedSize = 16;
        font.FixedSizeScaleMode = TextServer.FixedSizeScaleMode.Enabled;
        return font;
    }

    // Keep the supplied square PNG intact. Use its wordmark rectangle in both menus.
    internal static TextureRect Logo() => new()
    {
        Name = "SlayTheRuneLogo", MouseFilter = Control.MouseFilterEnum.Ignore,
        Texture = new AtlasTexture
        {
            Atlas = GD.Load<Texture2D>("res://BBT_STR/images/ui/SLAYTHERUNE_E-256X256.png"),
            Region = new Rect2(10, 106, 238, 42), FilterClip = true,
        },
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
    };

    internal static StyleBoxFlat Box(int stroke, bool inverted = false)
    {
        var box = new StyleBoxFlat
        {
            BgColor = inverted ? Colors.White : Colors.Black,
            BorderColor = Colors.White, AntiAliasing = false,
        };
        box.SetBorderWidthAll(stroke);
        return box;
    }

    internal static Button Button(string text, int size, int stroke = 3)
    {
        var button = new Button
        {
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            Text = text, ClipText = true, FocusMode = Control.FocusModeEnum.All,
        };
        button.AddThemeFontOverride("font", Font);
        button.AddThemeFontSizeOverride("font_size", size);
        button.AddThemeColorOverride("font_color", Colors.White);
        button.AddThemeColorOverride("font_focus_color", Colors.White);
        button.AddThemeStyleboxOverride("normal", Box(stroke));
        foreach (var state in new[] { "hover", "pressed", "hover_pressed" })
        {
            button.AddThemeColorOverride("font_" + state + "_color", Colors.Black);
            button.AddThemeStyleboxOverride(state, Box(stroke, true));
        }
        var focus = Box(2);
        focus.DrawCenter = false;
        focus.SetExpandMarginAll(4);
        button.AddThemeStyleboxOverride("focus", focus);
        return button;
    }

    internal static void Highlight(Button button, bool selected)
    {
        button.AddThemeStyleboxOverride("normal", Box(3, selected));
        button.AddThemeColorOverride("font_color", selected ? Colors.Black : Colors.White);
        button.AddThemeColorOverride("font_focus_color", selected ? Colors.Black : Colors.White);
    }

    internal static Texture2D SliderThumb()
    {
        using var image = Image.CreateEmpty(24, 34, false, Image.Format.Rgba8);
        image.Fill(Colors.Black);
        image.FillRect(new Rect2I(3, 3, 18, 28), Colors.White);
        image.FillRect(new Rect2I(10, 9, 4, 16), Colors.Black);
        return ImageTexture.CreateFromImage(image);
    }

    internal static void Corners(Control frame, int side, int inset = 8)
    {
        for (var i = 0; i < 4; i++)
        {
            var right = (i & 1) != 0;
            var bottom = i >= 2;
            var heart = new ColorRect
            {
                Name = (bottom ? "Bottom" : "Top") + (right ? "RightSoul" : "LeftSoul"),
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Material = Rainbow, Size = Vector2.One * side, PivotOffset = Vector2.One * (side / 2f),
                RotationDegrees = right != bottom ? 24 : -24,
            };
            frame.AddChild(heart);
            // The modal panels have no parent yet. Resolve offsets relative to their
            // anchors, so the first layout and later resizes place both souls correctly.
            heart.AnchorLeft = heart.AnchorRight = right ? 1 : 0;
            heart.AnchorTop = heart.AnchorBottom = bottom ? 1 : 0;
            var x = right ? -inset : inset;
            var y = bottom ? -inset : inset;
            heart.OffsetLeft = x - side / 2f;
            heart.OffsetRight = x + side / 2f;
            heart.OffsetTop = y - side / 2f;
            heart.OffsetBottom = y + side / 2f;
            heart.SetInstanceShaderParameter("phase", (right ? 0.5f : 0f) + (bottom ? 0.25f : 0f));
        }
    }

    // One 13 x 12 stepped heart, with a black keyline where it crosses the white frame.
    // Time only affects the artwork. No process callback survives when the menu closes.
    private static readonly ShaderMaterial Rainbow = new()
    {
        Shader = new Shader
        {
            Code = """
                shader_type canvas_item;
                instance uniform float phase = 0.0;
                bool soul(vec2 p) {
                    float x = abs(p.x);
                    if (p.y < 0.0 || p.y > 11.0) return false;
                    if (p.y == 0.0) return x >= 2.0 && x <= 4.0;
                    if (p.y == 1.0) return x >= 1.0 && x <= 5.0;
                    return x <= min(6.0, 11.0 - p.y);
                }
                void fragment() {
                    vec2 p = floor(UV * 15.0) - vec2(7.0, 1.0);
                    bool edge = soul(p + vec2(1,0)) || soul(p - vec2(1,0))
                             || soul(p + vec2(0,1)) || soul(p - vec2(0,1));
                    float h = phase - TIME / 5.0 + 0.75 * (p.y + 0.35 * p.x) / 12.0;
                    vec3 rgb = clamp(abs(fract(h + vec3(0, 0.6667, 0.3333)) * 6.0 - 3.0) - 1.0, 0.0, 1.0);
                    COLOR = soul(p) ? vec4(mix(vec3(0.16), vec3(1), rgb), 1.0)
                                    : vec4(0.0, 0.0, 0.0, edge ? 1.0 : 0.0);
                }
                """,
        },
    };
}
