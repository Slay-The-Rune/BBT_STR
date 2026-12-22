using Godot;

namespace BBT_STR.Combat;

/// <summary>Shared pixel theme for the controls and achievement gallery.</summary>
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

    internal static Panel WindowPanel()
    {
        var panel = new Panel
        {
            Size = new Vector2(1640, 932), TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        panel.AddThemeStyleboxOverride("panel", Box(8));
        Corners(panel, 58);
        var logo = Logo();
        logo.Position = new Vector2(644, 18);
        logo.Size = new Vector2(352, 62);
        panel.AddChild(logo);
        Line(panel, 48, 46, 496, 3);
        Star(556);
        Star(1084);
        Line(panel, 1096, 46, 496, 3);
        Line(panel, 48, 828, 1544, 3);
        return panel;

        void Star(int x)
        {
            Line(panel, x - 3, 32, 6, 30);
            Line(panel, x - 8, 39, 16, 16);
            Line(panel, x - 15, 44, 30, 6);
        }
    }

    internal static void Line(Control parent, int x, int y, int width, int height) =>
        parent.AddChild(new ColorRect
        {
            Color = Colors.White, MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = new Vector2(x, y), Size = new Vector2(width, height),
        });

    internal static void FitWindow(Control panel)
    {
        var viewport = panel.GetViewport();
        var bounds = viewport.GetVisibleRect();
        var safe = viewport.GetScreenTransform().AffineInverse() * (Rect2)DisplayServer.GetDisplaySafeArea();
        if (bounds.Intersects(safe)) bounds = bounds.Intersection(safe);
        var scale = Math.Min(bounds.Size.X / panel.Size.X, bounds.Size.Y / panel.Size.Y) * 0.94f;
        panel.Scale = Vector2.One * scale;
        panel.Position = (bounds.GetCenter() - panel.Size * scale / 2).Round();
    }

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
        var souls = new CornerMotion[4];
        for (var i = 0; i < souls.Length; i++)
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
            souls[i] = new CornerMotion(heart);
        }

        // One clock per frame, including in the pause menu. The opener can reenter the tree.
        SceneTree? tree = null;
        void Tick()
        {
            if (!frame.IsVisibleInTree()) return;
            var dt = Math.Clamp((float)frame.GetProcessDeltaTime(), 0f, 0.08f);
            foreach (var soul in souls) soul.Advance(dt);
        }
        void Connect()
        {
            tree = frame.GetTree();
            tree.ProcessFrame += Tick;
        }
        frame.TreeEntered += Connect;
        frame.TreeExiting += () =>
        {
            if (tree != null) tree.ProcessFrame -= Tick;
            tree = null;
        };
        if (frame.IsInsideTree()) Connect();
    }

    private sealed class CornerMotion(ColorRect heart)
    {
        // Cosmetic only. Each SOUL has independent timing and never uses run or pattern RNG.
        private readonly System.Random _random = new();
        private float _speed, _target, _inertia, _remaining;
        private float _breath, _breathRate;

        internal void Advance(float dt)
        {
            if (_remaining <= 0)
            {
                if (_breathRate == 0)
                {
                    _breath = _random.NextSingle() * Mathf.Tau;
                    _breathRate = Mathf.Tau / (2.1f + _random.NextSingle() * 1.7f);
                }
                var direction = _target == 0 ? (_random.Next(2) == 0 ? -1 : 1)
                    : Math.Sign(_target) * (_random.NextSingle() < 0.78f ? -1 : 1);
                _target = direction * (1.7f + _random.NextSingle() * 2.7f);
                _inertia = 0.24f + _random.NextSingle() * 0.36f;
                // Mix short swings with longer turns. Allow time for braking before a full lap.
                var turns = _random.NextSingle() < 0.55f ? 1.1f : 0.32f;
                _remaining += _inertia + (turns + _random.NextSingle() * 0.35f) * Mathf.Tau / Math.Abs(_target);
            }
            _remaining -= dt;

            // Integrate exponential drag. Changing the target preserves angular velocity,
            // so the SOUL coasts, slows to zero, then accelerates in the opposite direction.
            var change = (_target - _speed) * (1f - Mathf.Exp(-dt / _inertia));
            heart.Rotation += _target * dt - _inertia * change;
            _speed += change;
            _breath = (_breath + dt * _breathRate) % Mathf.Tau;
            heart.Scale = Vector2.One * (1f + 0.055f * Mathf.Sin(_breath));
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
