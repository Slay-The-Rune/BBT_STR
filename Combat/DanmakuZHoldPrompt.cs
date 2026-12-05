using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// Z 键教学提示：键帽、下压箭头，以及长按时的蓄力圆环。
/// 外观和手感照搬建筑师黄魂 CG（<c>Events/ArchitectYellowCg</c>）的提示：同一张 <c>KeyZ.png</c>、同一个按压着色器和圆环着色器、同一组弹簧参数。
/// 这里只留通用部分，不带 CG 的出手爆发和粒子。
/// 时间都吃调用方给的真实 delta，弹幕放慢时提示照常动。
/// </summary>
internal sealed class DanmakuZHoldPrompt
{
    private const string KeyZPath = "res://BBT_STR/images/ui/KeyZ.png";

    private const string KeyZResource = "BBT_STR/images/ui/KeyZ.png";

    private const float KeyScale = 0.5f;

    private const float KeyTexHeight = 95f;

    private const float KeyLoopHz = 1.35f;

    private const float KeyLoopApproach = 0.32f;

    private const float KeyLoopRelease = 0.58f;
    private const float TapLoopRelease = 0.46f;

    private const float KeySpring = 340f;

    private const float KeyDamp = 26f;

    private const float ArrowSpring = 460f;

    private const float ArrowDamp = 28f;

    private const float KeyTapKick = 14f;

    private const float ArrowTapKick = 18f;

    private const float KeySquashX = 0.11f;

    private const float KeySquashY = 0.16f;

    private const float KeyReleaseStretch = 0.045f;

    private const float KeyReleaseMax = 0.2f;

    private const float KeyDipPx = 3.5f;

    private const float KeyFlashDecay = 7.5f;

    private const float PromptPop = 0.05f;

    private const float PromptAppearPerSec = 4.2f;

    private const float PromptFadePerSec = 2.8f;

    private const float RingPadding = 36f;

    private const float RingFullPulse = 0.045f;

    private const float ChargeFullPulseHz = 22f;

    private const float ChargeRumblePx = 1.6f;

    private const float ChargeFullRumblePx = 3.4f;

    private static readonly Color RingColor = new(1f, 0.86f, 0.22f, 1f);

    private static readonly Color RingTrackColor = new(1f, 0.9f, 0.5f, 0.4f);

    private readonly Node2D _root;

    private readonly Sprite2D _key;

    private readonly ShaderMaterial _keyMaterial;

    private readonly Node2D _arrow;

    private readonly ColorRect _ring;

    private readonly ShaderMaterial _ringMaterial;
    private readonly bool _tap;

    private Vector2 _anchor;

    private float _clock;

    private float _alpha;

    private float _press;

    private float _pressVel;

    private float _arrowT;

    private float _arrowVel;

    private float _flash;

    private float _glow;

    private float _rumble;

    private bool _wasHeld;

    private bool _retiring;

    private DanmakuZHoldPrompt(
        Node2D root, Sprite2D key, ShaderMaterial keyMaterial, Node2D arrow, ColorRect ring,
        ShaderMaterial ringMaterial, bool tap)
    {
        _root = root;
        _key = key;
        _keyMaterial = keyMaterial;
        _arrow = arrow;
        _ring = ring;
        _ringMaterial = ringMaterial;
        _tap = tap;
    }

    /// <summary>淡出完了，可以释放。</summary>
    internal bool IsGone => _retiring && _alpha <= 0.001f;

    /// <summary>挂到 <paramref name="parent"/> 下。<paramref name="zIndex"/> 是绝对层级，要压在什么上面由调用方定。</summary>
    internal static DanmakuZHoldPrompt Create(Node parent, int zIndex, bool tap = false)
    {
        var root = new Node2D { Name = tap ? "ZTapPrompt" : "ZHoldPrompt", ZAsRelative = false, ZIndex = zIndex, Visible = false };
        parent.AddChildSafely(root);

        var keyTex = LoadKeyZ();
        if (keyTex == null)
            MainFile.Logger.Error("DanmakuZHoldPrompt could not load KeyZ.png");

        var keyMaterial = new ShaderMaterial { Shader = KeyPressShader };
        keyMaterial.SetShaderParameter("press", 0f);
        keyMaterial.SetShaderParameter("cap_end", 32f / KeyTexHeight);
        keyMaterial.SetShaderParameter("travel", 14f / KeyTexHeight);
        keyMaterial.SetShaderParameter("flash", 0f);
        keyMaterial.SetShaderParameter("glow", 0f);
        var key = new Sprite2D
        {
            Texture = keyTex,
            Centered = true,
            Scale = Vector2.One * KeyScale,
            Material = keyMaterial,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        root.AddChild(key);

        var arrow = new Node2D { Name = "ZArrow", Position = new Vector2(0f, -40f) };
        arrow.AddChild(new Polygon2D
        {
            Color = Colors.White,
            Polygon =
            [
                new Vector2(-3.2f, -20f),
                new Vector2(3.2f, -20f),
                new Vector2(3.2f, 1f),
                new Vector2(-3.2f, 1f),
            ],
        });
        arrow.AddChild(new Polygon2D
        {
            Color = Colors.White,
            Polygon =
            [
                new Vector2(0f, 16f),
                new Vector2(-11f, 1f),
                new Vector2(11f, 1f),
            ],
        });
        root.AddChild(arrow);

        var ringMaterial = new ShaderMaterial { Shader = RingShader };
        ringMaterial.SetShaderParameter("progress", 0f);
        ringMaterial.SetShaderParameter("glow", 0f);
        ringMaterial.SetShaderParameter("ring_color", RingColor);
        ringMaterial.SetShaderParameter("track_color", RingTrackColor);
        var ringSize = KeyTexHeight * KeyScale + RingPadding;
        var ring = new ColorRect
        {
            Size = new Vector2(ringSize, ringSize),
            Position = new Vector2(-ringSize, -ringSize) * 0.5f,
            PivotOffset = new Vector2(ringSize, ringSize) * 0.5f,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Material = ringMaterial,
            Visible = false,
            ZIndex = -1,
        };
        root.AddChild(ring);

        return new DanmakuZHoldPrompt(root, key, keyMaterial, arrow, ring, ringMaterial, tap);
    }

    /// <summary>键帽中心的全局坐标。</summary>
    internal void SetAnchorGlobal(Vector2 global) => _anchor = global;

    /// <summary>键帽和箭头加起来大约占多高，调用方据此把提示摆到框上方。</summary>
    internal static float KeyHalfHeight => KeyTexHeight * KeyScale * 0.5f;

    /// <summary>
    /// 每帧推进。没按住时循环演示「按下去」；按住时键帽压住，圆环按 <paramref name="charge01"/> 走满。
    /// </summary>
    internal void Tick(float dt, bool held, float charge01)
    {
        if (!GodotObject.IsInstanceValid(_root))
            return;

        _clock += dt;
        _flash = Mathf.MoveToward(_flash, 0f, dt * KeyFlashDecay);
        if (_retiring)
        {
            _alpha = Mathf.MoveToward(_alpha, 0f, dt * PromptFadePerSec);
            SpringCue(0f, 0f, dt);
            _glow = Mathf.MoveToward(_glow, 0f, dt * 4f);
            _rumble = Mathf.MoveToward(_rumble, 0f, dt * 18f);
            Place(Mathf.Clamp(charge01, 0f, 1f), showRing: false);
            _root.Visible = _alpha > 0.001f;
            return;
        }

        _alpha = Mathf.MoveToward(_alpha, 1f, dt * PromptAppearPerSec);
        _root.Visible = true;
        if (held && !_wasHeld)
        {
            _pressVel = Mathf.Max(_pressVel, KeyTapKick);
            _arrowVel = Mathf.Max(_arrowVel, ArrowTapKick);
            _flash = 1f;
        }

        _wasHeld = held;
        if (held)
        {
            SpringCue(1f, 1f, dt);
            var full = charge01 >= 0.999f;
            _glow = full ? 1f + 0.22f * (0.5f + 0.5f * Mathf.Sin(_clock * ChargeFullPulseHz)) : charge01;
            _rumble = full ? ChargeFullRumblePx : charge01 * ChargeRumblePx;
            Place(charge01, showRing: !_tap);
            return;
        }

        LoopTargets(_clock * KeyLoopHz, out var pressTarget, out var arrowTarget);
        SpringCue(pressTarget, arrowTarget, dt);
        _glow = 0.12f + 0.08f * Mathf.Sin(_clock * 3.2f);
        _rumble = 0f;
        Place(0f, showRing: !_tap);
    }

    /// <summary>开始淡出。之后再 <see cref="Tick"/> 直到 <see cref="IsGone"/>。</summary>
    internal void Retire() => _retiring = true;

    internal void Free()
    {
        if (GodotObject.IsInstanceValid(_root))
            _root.QueueFree();
    }

    private void SpringCue(float pressTarget, float arrowTarget, float dt)
    {
        var step = Mathf.Max(dt, 0.0001f);
        _pressVel += ((pressTarget - _press) * KeySpring - _pressVel * KeyDamp) * step;
        _press += _pressVel * step;
        _arrowVel += ((arrowTarget - _arrowT) * ArrowSpring - _arrowVel * ArrowDamp) * step;
        _arrowT += _arrowVel * step;
        _press = Mathf.Clamp(_press, -0.2f, 1.35f);
        _arrowT = Mathf.Clamp(_arrowT, -0.15f, 1.25f);
    }

    private void LoopTargets(float phase, out float pressTarget, out float arrowTarget)
    {
        var cycle = Mathf.PosMod(phase, 1f);
        if (cycle < KeyLoopApproach)
        {
            pressTarget = 0f;
            arrowTarget = 1f;
        }
        else if (cycle < (_tap ? TapLoopRelease : KeyLoopRelease))
        {
            pressTarget = 1f;
            arrowTarget = 1f;
        }
        else
        {
            pressTarget = 0f;
            arrowTarget = 0f;
        }
    }

    private void Place(float progress, bool showRing)
    {
        var press = _press;
        var clampedPress = Mathf.Clamp(press, 0f, 1f);
        var keyH = KeyTexHeight * KeyScale;
        var travel = 14f * KeyScale;
        var keyTop = -keyH * 0.5f + travel * clampedPress;

        const float tip = 16f;
        var above = keyTop - tip - 18f;
        var onKey = keyTop - tip + 2f;
        var along = Mathf.Clamp(_arrowT, -0.08f, 1.12f);
        _arrow.Position = new Vector2(0f, Mathf.Lerp(above, onKey, along));
        var hit = Mathf.Clamp((along - 0.72f) / 0.28f, 0f, 1.35f);
        _arrow.Scale = new Vector2(1f + 0.26f * hit, 1f - 0.22f * hit);
        _arrow.Modulate = new Color(1f, 1f - 0.08f * _flash, 1f - 0.25f * _flash, 1f);

        var sx = 1f + KeySquashX * press;
        var sy = 1f - KeySquashY * press;
        if (_pressVel < 0f)
        {
            var release = Mathf.Clamp(-_pressVel * KeyReleaseStretch, 0f, KeyReleaseMax);
            sy += release;
            sx -= release * 0.5f;
        }

        sx = Mathf.Clamp(sx, 0.84f, 1.22f);
        sy = Mathf.Clamp(sy, 0.74f, 1.28f);
        _key.Scale = new Vector2(sx, sy) * KeyScale;
        _key.Position = new Vector2(0f, KeyDipPx * clampedPress);

        _keyMaterial.SetShaderParameter("press", clampedPress);
        _keyMaterial.SetShaderParameter("flash", Mathf.Clamp(_flash, 0f, 1f));
        _keyMaterial.SetShaderParameter("glow", Mathf.Clamp(_glow, 0f, 1.6f));

        _ring.Visible = showRing;
        var pulse = progress >= 0.999f ? 1f + RingFullPulse * Mathf.Sin(_clock * ChargeFullPulseHz) : 1f;
        _ring.Scale = Vector2.One * pulse;
        _ringMaterial.SetShaderParameter("progress", Mathf.Clamp(progress, 0f, 1f));
        _ringMaterial.SetShaderParameter("glow", Mathf.Clamp(_glow, 0f, 1.6f));

        var rumble = _rumble > 0.05f
            ? new Vector2(Mathf.Sin(_clock * 92f), Mathf.Cos(_clock * 77f)) * _rumble
            : Vector2.Zero;
        _root.Scale = Vector2.One * (1f + PromptPop * _flash);
        _root.Modulate = Colors.White with { A = _alpha };
        _root.GlobalPosition = _anchor + rumble;
    }

    private static Texture2D? LoadKeyZ()
    {
        if (ResourceLoader.Exists(KeyZPath))
        {
            var imported = GD.Load<Texture2D>(KeyZPath);
            if (imported != null && imported.GetWidth() > 0)
                return imported;
        }

        using var stream = typeof(DanmakuZHoldPrompt).Assembly.GetManifestResourceStream(KeyZResource);
        if (stream == null)
            return null;

        var bytes = new byte[stream.Length];
        var read = 0;
        while (read < bytes.Length)
        {
            var n = stream.Read(bytes, read, bytes.Length - read);
            if (n <= 0)
                break;
            read += n;
        }

        var image = new Image();
        if (image.LoadPngFromBuffer(bytes) != Error.Ok)
            return null;

        return ImageTexture.CreateFromImage(image);
    }

    private static Shader KeyPressShader { get; } = new()
    {
        Code =
            """
            shader_type canvas_item;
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

    private static Shader RingShader { get; } = new()
    {
        Code =
            """
            shader_type canvas_item;
            uniform float progress = 0.0;
            uniform float glow = 0.0;
            uniform vec4 ring_color : source_color = vec4(1.0, 0.86, 0.22, 1.0);
            uniform vec4 track_color : source_color = vec4(1.0, 0.9, 0.5, 0.38);
            void fragment() {
                vec2 p = UV - vec2(0.5);
                float r = length(p);
                float band = smoothstep(0.30, 0.38, r) * (1.0 - smoothstep(0.48, 0.56, r));
                float core = smoothstep(0.39, 0.435, r) * (1.0 - smoothstep(0.435, 0.48, r));
                float ang = atan(p.x, -p.y);
                if (ang < 0.0)
                    ang += TAU;
                float t = clamp(progress, 0.0, 1.0);
                float on = ang <= t * TAU + 0.001 ? 1.0 : 0.0;
                float head = 0.0;
                if (t > 0.02 && t < 0.992) {
                    float d = abs(ang - t * TAU);
                    head = smoothstep(0.16, 0.0, d) * on;
                }
                float g = clamp(glow, 0.0, 1.6);
                vec3 col = mix(track_color.rgb, ring_color.rgb, on);
                col += vec3(1.0, 0.96, 0.75) * (head * 0.85 + core * on * 0.45);
                col *= 1.0 + g * (0.25 + on * 0.7);
                float alpha = band * mix(track_color.a, 1.0, on);
                alpha += core * on * (0.35 + g * 0.25);
                COLOR = vec4(col, alpha) * COLOR;
            }
            """,
    };
}
