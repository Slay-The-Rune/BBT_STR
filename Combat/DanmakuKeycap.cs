using Godot;

namespace BBT_STR.Combat;

/// <summary>A centered, non-interactive key. Set the parent scale to size the entire prompt.</summary>
internal sealed class DanmakuKeycap
{
    private const string Asset = "BBT_STR/images/ui/KeyBlank.png";
    private static readonly Lazy<Texture2D?> Blank = new(LoadBlank);
    private readonly Node2D _legend = new() { Name = "Legend" };
    private readonly ShaderMaterial _press;
    internal Node2D Root { get; } = new() { Name = "Keycap" };
    internal float Width { get; }

    internal DanmakuKeycap(string caption, TouchAction action)
        : this(DanmakuArenaHost.TouchPad != null ? TouchPadView.Label(action) : caption)
    {
    }

    // Inline lessons can supply the exact label already resolved for the
    // active touch layout, including a player's custom button name.
    internal DanmakuKeycap(string caption)
    {
        var touch = DanmakuArenaHost.TouchPad != null;
        var font = touch ? TouchPadView.ButtonFont : ThemeDB.FallbackFont;
        var size = caption.Length == 1 ? 46 : 40;
        var textWidth = font.GetStringSize(caption, fontSize: size).X;
        Width = Mathf.Clamp(textWidth + 52, 104, 300);
        _press = new ShaderMaterial { Shader = KeyPressShader };
        _press.SetShaderParameter("key_width", Width);
        var face = new Sprite2D
        {
            Name = "Blank",
            Texture = Blank.Value,
            Material = _press,
            Scale = new Vector2(Width / 104f, 1),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        Root.AddChild(face);
        Root.AddChild(_legend);
        // Keep the type undistorted as the key widens for Shift, Space or modifiers.
        _legend.Scale = Vector2.One * Mathf.Min(1, (Width - 40) / Mathf.Max(1, textWidth));
        var baseline = new Vector2(-textWidth / 2, (font.GetAscent(size) - font.GetDescent(size)) / 2);
        _legend.Draw += () =>
        {
            var ink = new Color("313942");
            _legend.DrawStringOutline(font, baseline, caption, fontSize: size, size: 1, modulate: ink);
            _legend.DrawString(font, baseline, caption, fontSize: size, modulate: ink);
        };
        SetPress(0);
    }

    internal void SetPress(float amount, float flash = 0, float glow = 0)
    {
        amount = Mathf.Clamp(amount, 0, 1);
        _press.SetShaderParameter("press", amount);
        _press.SetShaderParameter("flash", Mathf.Clamp(flash, 0, 1));
        _press.SetShaderParameter("glow", Mathf.Clamp(glow, 0, 1.6f));
        _legend.Position = new Vector2(0, -16 + 14 * amount);
    }

    internal static string Caption(IReadOnlyList<string>? bindings)
    {
        var binding = bindings?.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s))?.Trim();
        if (string.IsNullOrEmpty(binding))
            return "–";
        if (!binding.StartsWith("action:", StringComparison.OrdinalIgnoreCase))
            return binding;

        var action = binding["action:".Length..].Trim();
        if (InputMap.HasAction(action))
        {
            foreach (var input in InputMap.ActionGetEvents(action))
                if (input is InputEventKey key)
                    return key.Keycode != Key.None ? key.AsTextKeycode() : key.AsTextPhysicalKeycode();
        }
        return action.Length > 0 ? action : "–";
    }

    private static Texture2D? LoadBlank()
    {
        if (ResourceLoader.Exists("res://" + Asset)
            && GD.Load<Texture2D>("res://" + Asset) is { } tex)
            return tex;

        using var stream = typeof(DanmakuKeycap).Assembly.GetManifestResourceStream(Asset);
        if (stream == null)
            return null;
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        using var image = new Image();
        return image.LoadPngFromBuffer(bytes) == Error.Ok ? ImageTexture.CreateFromImage(image) : null;
    }

    private static Shader KeyPressShader { get; } = new()
    {
        Code =
            """
            shader_type canvas_item;
            uniform float key_width = 104.0;
            uniform float press = 0.0;
            uniform float cap_end = 0.337;
            uniform float travel = 0.147;
            uniform float flash = 0.0;
            uniform float glow = 0.0;
            void fragment() {
                float t = clamp(press, 0.0, 1.0) * travel;
                float y = UV.y;
                // Godot 4 不许在 fragment() 里 return，压下去露出的顶部在最后清空。
                bool gone = y < t;
                vec2 uv = UV;
                // Preserve both bevels. Only the empty middle strip stretches for long bindings.
                float x = UV.x * key_width;
                float inset = 24.0;
                float right = key_width - inset;
                uv.x = (x < inset ? x : (x > right ? 104.0 - (key_width - x)
                    : mix(inset, 104.0 - inset, (x - inset) / (right - inset)))) / 104.0;
                float cap_bottom = t + cap_end;
                if (y < cap_bottom) {
                    uv.y = y - t;
                } else {
                    float span = max(1.0 - cap_bottom, 0.001);
                    uv.y = mix(cap_end, 1.0, (y - cap_bottom) / span);
                }
                vec4 tex = texture(TEXTURE, uv);
                float pressed = clamp(press, 0.0, 1.0);
                if (y < cap_bottom)
                    tex.rgb *= mix(1.0, 0.72, pressed);
                vec2 px = TEXTURE_PIXEL_SIZE * 1.8;
                vec2 lo = vec2(0.0);
                vec2 hi = vec2(1.0);
                float a1 = texture(TEXTURE, clamp(uv + vec2(px.x, 0.0), lo, hi)).a;
                float a2 = texture(TEXTURE, clamp(uv - vec2(px.x, 0.0), lo, hi)).a;
                float a3 = texture(TEXTURE, clamp(uv + vec2(0.0, px.y), lo, hi)).a;
                float a4 = texture(TEXTURE, clamp(uv - vec2(0.0, px.y), lo, hi)).a;
                float edge = clamp(tex.a - min(min(a1, a2), min(a3, a4)), 0.0, 1.0);
                float g = clamp(glow, 0.0, 1.6);
                vec3 rim = vec3(1.0, 0.9, 0.32);
                tex.rgb += rim * edge * (0.45 + g * 0.85);
                tex.rgb += rim * tex.a * g * 0.16;
                tex.rgb = mix(tex.rgb, vec3(1.0), clamp(flash, 0.0, 1.0) * tex.a);
                COLOR = gone ? vec4(0.0) : tex * COLOR;
            }
            """,
    };
}
