using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Combat;

/// <summary>
/// 缠结盖在 TP 条上的藤蔓：爬上、轻轻收紧、扣 TP 时勒一下、结束时枯掉断开。
/// 贴图用 TP_ent / TP_ent_b，爬藤和摇摆用 shader。
/// </summary>
internal sealed class DanmakuTpBarEntangleFx
{
    private const float GrowSeconds = 0.62f;

    private const float TightDelaySeconds = 0.16f;

    private const float TightGrowSeconds = 0.46f;

    private const float WitherSeconds = 0.72f;

    private const float PunchSeconds = 0.34f;

    private const float IdleSwayDegrees = 2.35f;

    private const float IdleSwayPixels = 1.2f;

    private const float TightenPeriodSeconds = 2.65f;

    private const float TightenAttackSeconds = 0.14f;

    private const float TightenReleaseSeconds = 0.32f;

    private const float PreviewTighten = 0.42f;

    private enum Phase
    {
        Hidden,
        Grow,
        Idle,
        Wither,
    }

    private static readonly Shader ArtShader = new()
    {
        Code =
            """
            shader_type canvas_item;
            uniform float grow = 1.0;
            uniform float wither = 0.0;
            uniform float flash = 0.0;
            uniform float squeeze = 0.0;
            uniform float sway_time = 0.0;
            void fragment() {
                float along = UV.y;
                float end_fade = smoothstep(0.0, 0.22, along) * smoothstep(1.0, 0.78, along);
                float threshold = 1.0 - clamp(grow, 0.0, 1.0);
                float n = fract(sin(dot(floor(UV * vec2(18.0, 64.0)), vec2(12.9898, 78.233))) * 43758.5453);
                float front = along - threshold + (n - 0.5) * 0.07;
                float grow_mask = smoothstep(-0.01, 0.16, front);
                float front_pinch = (1.0 - smoothstep(0.0, 0.18, front)) * (1.0 - smoothstep(0.98, 1.0, grow));
                float pinch = clamp(max(1.0 - end_fade, front_pinch), 0.0, 1.0);
                vec2 uv = UV;
                float sway_pinch = sin(along * 17.0 + sway_time * 2.4) * squeeze * 0.035;
                uv.x = mix(uv.x, 0.5, pinch * 0.82 + sway_pinch);
                vec4 tex = texture(TEXTURE, clamp(uv, vec2(0.0), vec2(1.0)));
                float cell = fract(sin(dot(floor(UV * vec2(28.0, 70.0)), vec2(12.9898, 78.233))) * 43758.5453);
                float dead = smoothstep(wither * 1.2 - 0.18, wither * 1.2 + 0.02, cell);
                vec3 brown = vec3(0.32, 0.18, 0.08);
                tex.rgb = mix(tex.rgb, brown, clamp(wither * 1.35, 0.0, 1.0));
                tex.a *= end_fade * grow_mask * (1.0 - dead * clamp(wither, 0.0, 1.0));
                tex.rgb = mix(tex.rgb, vec3(1.0, 0.94, 0.62), clamp(flash, 0.0, 1.0) * tex.a);
                COLOR = tex * COLOR;
            }
            """,
    };

    private static readonly Shader TendrilShader = new()
    {
        Code =
            """
            shader_type canvas_item;
            uniform float grow = 1.0;
            uniform float wither = 0.0;
            uniform float flash = 0.0;
            uniform float squeeze = 0.0;
            uniform float sway_time = 0.0;
            uniform vec4 vine_dark : source_color = vec4(0.10, 0.28, 0.08, 1.0);
            uniform vec4 vine_light : source_color = vec4(0.55, 0.78, 0.24, 1.0);

            float strand(vec2 uv, float freq, float phase, float amp) {
                float taper = smoothstep(0.0, 0.2, uv.y) * smoothstep(1.0, 0.8, uv.y);
                float pulled = amp * (1.0 - squeeze * 0.55) * mix(0.15, 1.0, taper);
                float x = 0.5 + sin(uv.y * freq + phase + sway_time * 1.35) * pulled;
                float d = abs(uv.x - x);
                float half_width = mix(0.01, 0.055, taper);
                return smoothstep(half_width, half_width * 0.28, d);
            }

            void fragment() {
                float along = UV.y;
                float end_fade = smoothstep(0.0, 0.16, along) * smoothstep(1.0, 0.84, along);
                float threshold = 1.0 - clamp(grow, 0.0, 1.0);
                float n = fract(sin(dot(floor(UV * vec2(22.0, 70.0)), vec2(12.9898, 78.233))) * 43758.5453);
                float front = along - threshold + (n - 0.5) * 0.08;
                float grow_mask = smoothstep(-0.02, 0.14, front);
                float body = strand(UV, 16.0, 0.4, 0.36);
                body = max(body, strand(UV, 11.5, 2.1, 0.44));
                body = max(body, strand(UV, 21.0, 4.0, 0.24));
                float highlight = strand(UV + vec2(0.015, 0.0), 16.0, 0.4, 0.36);
                vec3 col = mix(vine_dark.rgb, vine_light.rgb, clamp(highlight * 1.4, 0.0, 1.0));
                float cell = fract(sin(dot(floor(UV * vec2(36.0, 80.0)), vec2(12.9898, 78.233))) * 43758.5453);
                float dead = smoothstep(wither * 1.15 - 0.12, wither * 1.15 + 0.08, cell);
                col = mix(col, vec3(0.30, 0.16, 0.07), clamp(wither * 1.4, 0.0, 1.0));
                col = mix(col, vec3(1.0, 0.95, 0.7), clamp(flash, 0.0, 1.0));
                float alpha = body * end_fade * grow_mask * (1.0 - dead * clamp(wither, 0.0, 1.0));
                COLOR = vec4(col, alpha) * COLOR;
            }
            """,
    };

    private readonly Control _root;

    private readonly ShaderMaterial _tendrilMat;

    private readonly ShaderMaterial _wrapMat;

    private readonly ShaderMaterial _tightMat;

    private readonly Vector2 _restPosition;

    private Phase _phase = Phase.Hidden;

    private float _phaseTime;

    private float _idleTime;

    private float _punch;

    private float _previewPressure;

    private float _previewPressureTarget;

    private DanmakuTpBarEntangleFx(
        Control root,
        ShaderMaterial tendrilMat,
        ShaderMaterial wrapMat,
        ShaderMaterial tightMat)
    {
        _root = root;
        _tendrilMat = tendrilMat;
        _wrapMat = wrapMat;
        _tightMat = tightMat;
        _restPosition = root.Position;
    }

    internal static DanmakuTpBarEntangleFx Create(Control parent, Vector2 barOrigin, Vector2 barSize)
    {
        var tendrilPad = new Vector2(22f, 8f);
        var root = new Control
        {
            Name = "EntangleVines",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = barOrigin - new Vector2(0f, tendrilPad.Y * 0.5f),
            Size = barSize + new Vector2(0f, tendrilPad.Y),
            PivotOffset = (barSize + new Vector2(0f, tendrilPad.Y)) * 0.5f,
            Visible = false,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };

        var tendrilMat = new ShaderMaterial { Shader = TendrilShader };
        var tendrils = new ColorRect
        {
            Name = "Tendrils",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = new Vector2(-tendrilPad.X, 0f),
            Size = new Vector2(barSize.X + tendrilPad.X * 2f, barSize.Y + tendrilPad.Y),
            Color = Colors.White,
            Material = tendrilMat,
        };
        root.AddChildSafely(tendrils);

        var wrapHeight = barSize.Y + tendrilPad.Y;
        var wrapWidth = 191f * (wrapHeight / 877f);
        var wrapMat = new ShaderMaterial { Shader = ArtShader };
        var wrap = new TextureRect
        {
            Name = "Wrap",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = new Vector2((barSize.X - wrapWidth) * 0.5f, 0f),
            Size = new Vector2(wrapWidth, wrapHeight),
            Texture = TryLoad(DanmakuTpBarAssets.EntangledVinesWrap),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            Material = wrapMat,
        };
        root.AddChildSafely(wrap);

        var tightMat = new ShaderMaterial { Shader = ArtShader };
        var tight = new TextureRect
        {
            Name = "Tight",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = new Vector2(0f, tendrilPad.Y * 0.5f),
            Size = barSize,
            Texture = TryLoad(DanmakuTpBarAssets.EntangledVines),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            Material = tightMat,
        };
        root.AddChildSafely(tight);

        parent.AddChildSafely(root);
        var fx = new DanmakuTpBarEntangleFx(root, tendrilMat, wrapMat, tightMat);
        fx.ApplyUniforms(grow: 0f, tightGrow: 0f, wither: 0f, flash: 0f, squeeze: 0f);
        return fx;
    }

    internal void SetBound(bool bound)
    {
        if (bound)
        {
            if (_phase is Phase.Grow or Phase.Idle)
                return;

            _phase = Phase.Grow;
            _phaseTime = 0f;
            _root.Visible = true;
            _root.Modulate = Colors.White;
            _root.RotationDegrees = -8f;
            _root.Scale = new Vector2(0.92f, 0.92f);
            return;
        }

        if (_phase is Phase.Hidden)
            return;

        _phase = Phase.Wither;
        _phaseTime = 0f;
        _root.Visible = true;
    }

    internal void Punch()
    {
        if (_phase is Phase.Hidden or Phase.Wither)
            return;

        _punch = 1f;
    }

    internal void SetPreviewPressure(bool active) => _previewPressureTarget = active ? 1f : 0f;

    internal void Tick(float delta)
    {
        if (_phase == Phase.Hidden)
            return;

        _idleTime += delta;
        _phaseTime += delta;
        _punch = Mathf.Max(0f, _punch - delta / PunchSeconds);
        _previewPressure = Mathf.Lerp(_previewPressure, _previewPressureTarget, 1f - Mathf.Exp(-8f * delta));

        var grow = 1f;
        var tightGrow = 1f;
        var wither = 0f;
        var sway = Mathf.Sin(_idleTime * 1.65f) * IdleSwayDegrees;
        var swayX = Mathf.Sin(_idleTime * 2.15f) * IdleSwayPixels;
        var breathe = 1f + Mathf.Sin(_idleTime * 2.5f) * 0.012f;
        var tighten = TightenAmount();
        var punchWave = Mathf.Sin(Mathf.Clamp(_punch, 0f, 1f) * Mathf.Pi);
        var squeeze = Mathf.Clamp(tighten * 0.85f + punchWave * 0.35f + _previewPressure * PreviewTighten, 0f, 1f);

        switch (_phase)
        {
            case Phase.Grow:
            {
                var t = Mathf.Clamp(_phaseTime / GrowSeconds, 0f, 1f);
                grow = EaseOutCubic(t);
                tightGrow = EaseOutCubic(Mathf.Clamp((_phaseTime - TightDelaySeconds) / TightGrowSeconds, 0f, 1f));
                var settle = 1f + Mathf.Sin(t * Mathf.Pi) * 0.07f;
                _root.Scale = new Vector2(settle + squeeze * 0.05f, settle - squeeze * 0.04f) * breathe;
                _root.RotationDegrees = Mathf.Lerp(-9f, sway, grow);
                _root.Position = _restPosition + new Vector2(Mathf.Lerp(-14f, swayX, grow), 0f);
                _root.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(t * 2.2f, 0f, 1f));
                if (t >= 1f)
                {
                    _phase = Phase.Idle;
                    _phaseTime = 0f;
                }

                break;
            }
            case Phase.Idle:
            {
                var squashX = 1f + punchWave * 0.16f + squeeze * 0.045f;
                var squashY = 1f - punchWave * 0.12f - squeeze * 0.03f;
                _root.Scale = new Vector2(squashX, squashY) * breathe;
                _root.RotationDegrees = sway + punchWave * 1.5f;
                _root.Position = _restPosition + new Vector2(swayX, punchWave * 1.5f);
                _root.Modulate = Colors.White;
                break;
            }
            case Phase.Wither:
            {
                var t = Mathf.Clamp(_phaseTime / WitherSeconds, 0f, 1f);
                wither = EaseInOut(Mathf.Clamp(t / 0.72f, 0f, 1f));
                var snap = EaseInCubic(Mathf.Clamp((t - 0.42f) / 0.58f, 0f, 1f));
                grow = 1f;
                tightGrow = 1f - snap;
                _root.Scale = new Vector2(1f + snap * 0.12f, 1f - snap * 0.18f);
                _root.RotationDegrees = sway + snap * 18f;
                _root.Position = _restPosition + new Vector2(swayX + snap * 8f, snap * 22f);
                var fade = 1f - EaseInCubic(Mathf.Clamp((t - 0.38f) / 0.62f, 0f, 1f));
                _root.Modulate = new Color(1f, 1f, 1f, fade);
                if (t >= 1f)
                {
                    _phase = Phase.Hidden;
                    _root.Visible = false;
                    _root.RotationDegrees = 0f;
                    _root.Scale = Vector2.One;
                    _root.Position = _restPosition;
                    _root.Modulate = Colors.White;
                    _punch = 0f;
                }

                break;
            }
        }

        ApplyUniforms(grow, tightGrow, wither, punchWave, squeeze);
    }

    private float TightenAmount()
    {
        var cycle = _idleTime % TightenPeriodSeconds;
        if (cycle < TightenAttackSeconds)
            return cycle / TightenAttackSeconds;

        if (cycle < TightenAttackSeconds + TightenReleaseSeconds)
            return 1f - (cycle - TightenAttackSeconds) / TightenReleaseSeconds;

        return 0f;
    }

    private void ApplyUniforms(float grow, float tightGrow, float wither, float flash, float squeeze)
    {
        Set(_tendrilMat, grow, wither, flash, squeeze);
        Set(_wrapMat, grow, wither, flash, squeeze);
        Set(_tightMat, tightGrow, wither, flash, squeeze * 0.65f);
    }

    private void Set(ShaderMaterial material, float grow, float wither, float flash, float squeeze)
    {
        material.SetShaderParameter("grow", grow);
        material.SetShaderParameter("wither", wither);
        material.SetShaderParameter("flash", flash);
        material.SetShaderParameter("squeeze", squeeze);
        material.SetShaderParameter("sway_time", _idleTime);
    }

    private static float EaseOutCubic(float t) => 1f - Mathf.Pow(1f - Mathf.Clamp(t, 0f, 1f), 3f);

    private static float EaseInCubic(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        return t * t * t;
    }

    private static float EaseInOut(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        return t < 0.5f ? 2f * t * t : 1f - Mathf.Pow(-2f * t + 2f, 2f) / 2f;
    }

    private static Texture2D? TryLoad(string path) =>
        ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
}
