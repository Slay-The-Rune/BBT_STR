using Godot;
using MegaCrit.Sts2.Core.Nodes;

namespace BBT_STR.Combat;

/// <summary>Original suction, lens, negative and collapse at the original rate.</summary>
internal static class DanmakuTimeStopFx
{
    internal const float IntroSeconds = 1.9f;
    private static Session Data => SoulSimulation.State<Session>();
    private static readonly Lazy<Shader> Wave = new(() => new Shader { Code = WaveShaderCode });
    private sealed class Session
    {
        internal ColorRect? Screen;
        internal ShaderMaterial? Material;
        internal Vector2 Origin;
        internal float Elapsed;
        internal bool HoldMode;
        internal CyanPocketWatch? Watch;
    }

    internal static void BeginIntro(Vector2 center)
    {
        End();
        var parent = SoulSimulation.Practice?.Arena.Node ?? NGame.Instance as Control ?? SoulSimulation.CurrentArena?.Node;
        if (!GodotObject.IsInstanceValid(parent)) return;

        var data = Data;
        data.Elapsed = 0;
        data.Origin = center;
        data.Material = new ShaderMaterial { Shader = Wave.Value };
        data.Screen = new ColorRect
        {
            Name = "CyanTimeStopWave",
            Material = data.Material,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ProcessMode = Node.ProcessModeEnum.Always,
            TopLevel = true,
            ZAsRelative = false,
            ZIndex = 180,
        };
        parent!.AddChild(data.Screen);
        data.Watch = CyanPocketWatch.Create();
        Tick(0, false);
    }

    internal static void Tick(float dt, bool blocked)
    {
        var data = Data;
        if (data.Screen is not { } screen || !GodotObject.IsInstanceValid(screen)) return;
        screen.Visible = !blocked;
        var size = screen.GetViewportRect().Size;
        if (size.X < 1 || size.Y < 1) return;
        data.Elapsed += dt;
        data.Watch?.Tick(data.Elapsed,blocked);
        if (blocked) return;
        var resized = screen.Size != size;
        if (resized) screen.Size = size;
        if (!data.HoldMode || resized) SyncShader();
    }

    internal static void EnterHoldGray()
    {
        Data.HoldMode = true;
        SyncShader();
    }

    internal static void End()
    {
        if (Data.Screen is { } screen && GodotObject.IsInstanceValid(screen))
        {
            screen.Hide();
            screen.QueueFree();
        }
        Data.Screen = null;
        Data.Material = null;
        Data.Watch?.Dispose();
        Data.Watch = null;
        Data.HoldMode = false;
    }

    private static void SyncShader()
    {
        if (Data.Material == null || Data.Screen == null || !GodotObject.IsInstanceValid(Data.Screen))
            return;

        var size = Data.Screen.Size;
        if (size.X < 1f)
            size = new Vector2(1920f, 1080f);

        var cover = size.Length() * 0.72f;
        var t = Data.HoldMode ? 1f : Mathf.Clamp(Data.Elapsed / IntroSeconds, 0f, 1f);

        // Flo / Lens / 反色 / 彩色化 / 灰
        float flo;
        float floScale;
        float lensRadius;
        float lensStrength;
        float lensWidth;
        float impact;
        float invert;
        float invert2;
        float colorize;
        float radialBlur;
        float ringBlur;
        float hold;
        float ripple;
        float pinch;

        if (Data.HoldMode)
        {
            flo = 0f;
            floScale = 180f;
            lensRadius = cover;
            lensStrength = 0f;
            lensWidth = cover * 0.5f;
            impact = 0f;
            invert = 0f;
            invert2 = 0f;
            colorize = 0f;
            radialBlur = 0f;
            ringBlur = 0f;
            hold = 1f;
            ripple = 0f;
            pinch = 0f;
        }
        else if (t < 0.10f)
        {
            // —— Z 瞬间：Flo 爆发，Lens 萌芽 ——
            var u = t / 0.10f;
            var burst = Mathf.Sin(Mathf.Clamp(u, 0f, 1f) * Mathf.Pi);
            var suck = Mathf.Lerp(1.2f, -0.35f, EaseOutCubic(u));
            flo = suck * (0.55f + burst * 0.9f);
            floScale = Mathf.Lerp(90f, 220f, EaseOutCubic(u));
            lensRadius = Mathf.Lerp(30f, cover * 0.14f, u * u);
            lensStrength = burst * 0.7f;
            lensWidth = Mathf.Lerp(60f, 110f, u);
            impact = burst * 0.55f;
            invert = 0f;
            invert2 = 0f;
            colorize = 0f;
            radialBlur = burst * 0.4f;
            ringBlur = burst * 0.9f;
            hold = 0f;
            ripple = burst * 0.7f;
            pinch = Mathf.Max(0f, suck) * 0.35f;
        }
        else if (t < 0.48f)
        {
            // —— Lens 慢外扩 ——
            var u = (t - 0.10f) / 0.38f;
            var ease = EaseInOut(u); // 中段匀速感，避免冲到满
            flo = Mathf.Lerp(-0.12f, 0.08f, ease);
            floScale = Mathf.Lerp(220f, 340f, ease);
            lensRadius = Mathf.Lerp(cover * 0.14f, cover * 1.05f, ease);
            lensStrength = Mathf.Lerp(0.65f, 1.15f, ease);
            lensWidth = Mathf.Lerp(110f, 200f, ease); // 波前加宽，圈上模糊更明显
            impact = Mathf.Lerp(0.45f, 0.9f, ease);
            invert = EaseInOut(u) * 0.85f;
            invert2 = 0f;
            colorize = EaseInOut(u) * 0.75f;
            radialBlur = Mathf.Lerp(0.25f, 0.55f, ease);
            ringBlur = Mathf.Lerp(1.1f, 1.75f, ease);
            hold = 0f;
            ripple = Mathf.Lerp(0.65f, 1.15f, ease);
            pinch = 0.04f * (1f - ease);
        }
        else if (t < 0.56f)
        {
            // —— 圈内反色峰值 ——
            var u = (t - 0.48f) / 0.08f;
            var peak = Mathf.Sin(u * Mathf.Pi);
            flo = 0.06f + peak * 0.12f;
            floScale = 360f;
            lensRadius = cover * 1.05f;
            lensStrength = Mathf.Lerp(1.15f, 0.95f, EaseOutCubic(u));
            lensWidth = Mathf.Lerp(200f, 210f, u);
            impact = Mathf.Lerp(0.9f, 0.5f, EaseOutCubic(u));
            invert = Mathf.Lerp(0.85f, 1f, peak);
            invert2 = 0f;
            colorize = Mathf.Lerp(0.75f, 1f, peak);
            radialBlur = Mathf.Lerp(0.55f, 0.4f, EaseOutCubic(u));
            ringBlur = Mathf.Lerp(1.75f, 1.35f, EaseOutCubic(u));
            hold = 0f;
            ripple = Mathf.Lerp(1.15f, 0.9f, EaseOutCubic(u));
            pinch = peak * 0.08f;
        }
        else if (t < 0.88f)
        {
            // —— Lens 慢收回 ——
            var u = (t - 0.56f) / 0.32f;
            var pull = EaseInOut(u); // 比 EaseOut 更匀，尾段也不猛抽
            var breath = Mathf.Sin(u * Mathf.Pi);
            flo = 0.18f * breath * (1f - pull * 0.5f);
            floScale = Mathf.Lerp(360f, 140f, pull);
            lensRadius = Mathf.Lerp(cover * 1.02f, cover * 0.08f, pull)
                         + Mathf.Sin(u * Mathf.Pi * 1.6f) * cover * 0.01f * (1f - pull);
            lensStrength = Mathf.Lerp(0.95f, 0.4f, pull) + breath * 0.15f * (1f - pull);
            lensWidth = Mathf.Lerp(210f, 90f, pull);
            impact = Mathf.Lerp(0.5f, 0.18f, pull) + breath * 0.1f * (1f - pull);
            invert = Mathf.Lerp(1f, 0.55f, pull);
            invert2 = Mathf.Lerp(0f, 0.65f, EaseInOut(Mathf.Clamp((u - 0.2f) / 0.55f, 0f, 1f)))
                      * (1f - pull * 0.35f);
            colorize = Mathf.Lerp(1f, 0.4f, pull);
            radialBlur = Mathf.Lerp(0.4f, 0.2f, pull);
            ringBlur = Mathf.Lerp(1.6f, 1.1f, pull) + breath * 0.25f * (1f - pull);
            hold = pull * pull * 0.3f;
            ripple = Mathf.Lerp(0.9f, 0.35f, pull) + breath * 0.15f * (1f - pull);
            pinch = 0.06f + pull * 0.32f;
        }
        else
        {
            // —— 收到尽 → 灰 ——
            var u = (t - 0.88f) / 0.12f;
            var ease = EaseInOut(u);
            flo = 0f;
            floScale = 120f;
            lensRadius = Mathf.Lerp(cover * 0.08f, 1f, ease);
            lensStrength = Mathf.Lerp(0.35f, 0f, ease);
            lensWidth = Mathf.Lerp(90f, 40f, ease);
            impact = Mathf.Lerp(0.15f, 0f, ease);
            invert = Mathf.Lerp(0.4f, 0f, ease);
            invert2 = Mathf.Lerp(0.25f, 0f, ease);
            colorize = Mathf.Lerp(0.3f, 0f, ease);
            radialBlur = Mathf.Lerp(0.15f, 0f, ease);
            ringBlur = Mathf.Lerp(0.8f, 0f, ease);
            hold = Mathf.Lerp(0.3f, 1f, ease);
            ripple = Mathf.Lerp(0.25f, 0f, ease);
            pinch = Mathf.Lerp(0.32f, 0f, ease);
        }

        var localCenter = Data.Origin;
        if (Data.Screen != null && GodotObject.IsInstanceValid(Data.Screen))
            localCenter = Data.Screen.GetGlobalTransformWithCanvas().AffineInverse() * Data.Origin;

        Data.Material.SetShaderParameter("center", localCenter);
        Data.Material.SetShaderParameter("flo_amount", flo);
        Data.Material.SetShaderParameter("flo_scale", floScale);
        Data.Material.SetShaderParameter("lens_radius", lensRadius);
        Data.Material.SetShaderParameter("lens_strength", lensStrength);
        Data.Material.SetShaderParameter("lens_width", lensWidth);
        Data.Material.SetShaderParameter("impact", impact);
        Data.Material.SetShaderParameter("invert_amount", invert);
        Data.Material.SetShaderParameter("invert2_amount", invert2);
        Data.Material.SetShaderParameter("colorize", colorize);
        Data.Material.SetShaderParameter("radial_blur", radialBlur);
        Data.Material.SetShaderParameter("ring_blur", ringBlur);
        Data.Material.SetShaderParameter("hold", hold);
        Data.Material.SetShaderParameter("ripple", ripple);
        Data.Material.SetShaderParameter("pinch", pinch);
        Data.Material.SetShaderParameter("fade_out", 0f);
        Data.Material.SetShaderParameter("resolution", size);
        if (Data.HoldMode && SoulSimulation.CurrentArena is { } arena)
        {
            var field = arena.BulletField;
            var transform = field.Node.GetGlobalTransformWithCanvas();
            var bounds = transform * field.PlayableBounds;
            Data.Material.SetShaderParameter("interior",new Vector4(bounds.Position.X,bounds.Position.Y,bounds.End.X,bounds.End.Y));
            Data.Material.SetShaderParameter("border",arena.CurrentFrameThickness * transform.X.Length());
        }
    }

    private static float EaseInOut(float u)
    {
        u = Mathf.Clamp(u, 0f, 1f);
        return u * u * (3f - 2f * u);
    }

    private static float EaseOutCubic(float u)
    {
        u = Mathf.Clamp(u, 0f, 1f);
        var inv = 1f - u;
        return 1f - inv * inv * inv;
    }

    private const string WaveShaderCode =
        """
        shader_type canvas_item;

        uniform sampler2D screen_texture : hint_screen_texture, repeat_disable, filter_linear;

        uniform vec2 center = vec2(960.0, 540.0);
        uniform float flo_amount = 0.0;
        uniform float flo_scale = 180.0;
        uniform float lens_radius = 200.0;
        uniform float lens_strength = 0.0;
        uniform float lens_width = 160.0;
        uniform float impact = 0.0;
        uniform float invert_amount = 0.0;
        uniform float invert2_amount = 0.0;
        uniform float colorize = 0.0;
        uniform float radial_blur = 0.0;
        uniform float ring_blur = 0.0;
        uniform float hold = 0.0;
        uniform float ripple = 0.0;
        uniform float pinch = 0.0;
        uniform float fade_out = 0.0;
        uniform vec2 resolution = vec2(1920.0, 1080.0);
        uniform vec4 interior;
        uniform float border;

        vec2 to_uv(vec2 pixel) {
            return clamp(pixel / resolution, vec2(0.0), vec2(1.0));
        }

        // AE CC Flo Motion 近似：knot 处吸/吐 + 轻涡旋，falloff 控制浓度
        vec2 apply_flo(vec2 pixel, vec2 dir, float dist) {
            float scale = max(flo_scale, 8.0);
            float fall = scale / (dist + scale);
            fall = fall * fall; // 中心更浓
            float amt = flo_amount * fall;
            // 正：吸（采样更外 → 画面涌向中心）；负：吐
            vec2 sucked = center + dir * dist * (1.0 + amt * 0.55);
            vec2 tang = vec2(-dir.y, dir.x);
            sucked += tang * amt * 18.0;
            return sucked;
        }

        // 圆形水波 Lens：球面鼓起 + 波前折射（无硬边圆）
        vec2 apply_lens(vec2 pixel, vec2 dir, float dist) {
            float front = max(lens_radius, 1.0);
            float width = max(lens_width, 40.0);
            float cover = 1.0 - smoothstep(front - width, front + width * 0.65, dist);
            float nd = clamp(dist / front, 0.0, 1.35);
            float bulge = sin(clamp(nd, 0.0, 1.0) * 3.14159265) * cover;
            float band = dist - front;
            float env = exp(-abs(band) / (width * 0.55));
            float water = (sin(band * 0.052) * 0.65 + sin(band * 0.11) * 0.35) * env;
            float warpPx = bulge * lens_strength * 90.0 + water * ripple * 48.0;
            float pinchAmt = pinch * cover * cover * 0.3;
            vec2 warped = pixel + dir * warpPx;
            return mix(warped, center, pinchAmt);
        }

        vec3 sample_radial(vec2 uv, vec2 dir, float blur_amt) {
            vec3 acc = vec3(0.0);
            float wsum = 0.0;
            for (int i = 0; i < 9; i++) {
                float fi = float(i);
                float w = 1.0 - fi / 9.0;
                vec2 offOut = dir * blur_amt * 0.022 * fi;
                vec2 offIn = -dir * blur_amt * 0.014 * fi * (0.35 + abs(flo_amount) * 0.25);
                acc += texture(screen_texture, clamp(uv + offOut, vec2(0.0), vec2(1.0))).rgb * w;
                acc += texture(screen_texture, clamp(uv + offIn, vec2(0.0), vec2(1.0))).rgb * w * 0.55;
                wsum += w * 1.55;
            }
            return acc / max(wsum, 0.001);
        }

        vec3 jojo_invert(vec3 c) {
            vec3 inv = vec3(1.0) - c;
            inv = mix(inv, inv.bgr * vec3(1.15, 0.82, 0.72), 0.42);
            inv = (inv - 0.5) * 1.2 + 0.5;
            return clamp(inv, 0.0, 1.0);
        }

        vec3 soft_invert(vec3 c) {
            float lum = dot(c, vec3(0.299, 0.587, 0.114));
            vec3 inv = vec3(1.0) - c;
            inv = mix(inv, vec3(lum) * vec3(0.85, 1.05, 1.15), 0.28);
            inv = mix(inv, inv.gbr * vec3(0.95, 1.05, 1.12), 0.22);
            inv = (inv - 0.5) * 1.08 + 0.52;
            return clamp(inv, 0.0, 1.0);
        }

        // 反色期彩色化：暖橙天空 / 冷青阴影 + 轻彩虹色散（对齐 time 负片帧）
        vec3 apply_colorize(vec3 c, float amount) {
            float a = clamp(amount, 0.0, 1.0);
            if (a < 0.001) {
                return c;
            }
            float lum = dot(c, vec3(0.299, 0.587, 0.114));
            vec3 warm = vec3(1.12, 0.48, 0.1);
            vec3 cold = vec3(0.18, 0.92, 1.12);
            vec3 mid = vec3(0.95, 0.35, 0.85);
            vec3 pal = mix(warm, cold, smoothstep(0.12, 0.78, lum));
            pal = mix(pal, mid, smoothstep(0.35, 0.55, lum) * (1.0 - smoothstep(0.55, 0.75, lum)) * 0.35);
            vec3 mixed = mix(c, mix(c, pal, 0.72), a);
            // 饱和度上推
            mixed = mix(vec3(lum), mixed, 1.0 + a * 0.55);
            return clamp(mixed, 0.0, 1.0);
        }

        vec3 stopped(vec3 pixel) {
            float g = pow(dot(pixel, vec3(0.299,0.587,0.114)),0.85);
            float silver = max(g*0.51,(g*0.88-0.5)*1.35+0.45);
            return vec3(0.88,0.96,1.0)*silver + vec3(0.0,0.012,0.023);
        }

        vec3 wave(vec2 uv) {
            vec2 pixel = uv * resolution;
            float dist = distance(pixel, center);
            vec2 dir = normalize(pixel - center + vec2(0.001));

            vec2 flo_px = apply_flo(pixel, dir, dist);
            vec2 flo_dir = normalize(flo_px - center + vec2(0.001));
            float flo_dist = distance(flo_px, center);
            vec2 lens_px = apply_lens(flo_px, flo_dir, flo_dist);
            vec2 sample_uv = to_uv(lens_px);

            float front = max(lens_radius, 1.0);
            float width = max(lens_width, 40.0);
            float cover = 1.0 - smoothstep(front - width * 0.55, front + width * 0.35, dist);
            float band = dist - front;
            float env = exp(-abs(band) / (width * 0.55));
            // 圈上更宽的模糊带
            float ringEnv = exp(-abs(band) / (width * 0.95));

            // 圈内轻模糊 + 波前/圈上高径向模糊
            float blur = radial_blur * cover * 0.45 + ring_blur * ringEnv;
            vec3 raw = texture(screen_texture, sample_uv).rgb;
            vec3 blurred = sample_radial(sample_uv, dir, blur);
            float blurMix = clamp(cover * 0.35 + ringEnv * clamp(ring_blur, 0.0, 2.0) * 0.85 + abs(flo_amount) * 0.2, 0.0, 1.0);
            vec3 base = mix(raw, blurred, blurMix);
            float lum = dot(base, vec3(0.299, 0.587, 0.114));

            vec3 cold = vec3(0.22, 0.95, 1.05);
            vec3 warm = vec3(1.05, 0.30, 0.10);
            vec3 graded = mix(warm * (1.0 - lum), cold * (0.42 + lum), clamp(lum * 1.4, 0.0, 1.0));
            graded = mix(base, graded, 0.8);
            graded = (graded - 0.5) * (1.35 + impact) + 0.5;

            vec2 ch = dir * ((impact * 0.007 + abs(flo_amount) * 0.004 + ripple * env * 0.004) * cover);
            float cr = texture(screen_texture, clamp(sample_uv + ch, vec2(0.0), vec2(1.0))).r;
            float cb = texture(screen_texture, clamp(sample_uv - ch, vec2(0.0), vec2(1.0))).b;
            graded.r = mix(graded.r, cr, impact * 0.6 * cover);
            graded.b = mix(graded.b, cb, impact * 0.6 * cover);

            // 反色 / 二次反色 / 彩色化：严格乘 cover，绝不泄漏到圈外
            float invW = clamp(invert_amount, 0.0, 1.0) * cover;
            float inv2W = clamp(invert2_amount, 0.0, 1.0) * cover;
            graded = mix(graded, jojo_invert(graded), invW);
            graded = mix(graded, soft_invert(graded), inv2W);

            float colorW = clamp(colorize, 0.0, 1.0) * cover * max(invW, inv2W * 0.9);
            colorW = max(colorW, clamp(colorize, 0.0, 1.0) * cover * 0.25);
            graded = apply_colorize(graded, colorW);

            // 圈外 = 原画面；圈内 = 分级+反色
            vec3 introColor = mix(raw, graded, cover);
            introColor += env * vec3(0.4, 0.92, 1.0) * ripple * 0.12 * cover * (1.0 - hold);
            float floFlash = abs(flo_amount) * exp(-dist / max(flo_scale, 1.0));
            introColor += vec3(0.55, 1.0, 1.05) * floFlash * 0.2 * (1.0 - hold);

            return mix(introColor,stopped(raw),hold);
        }

        void fragment() {
            vec4 texel = texture(screen_texture, SCREEN_UV);
            if (hold >= 0.999) {
                // No lens sampling or blur during the hold.
                vec2 p = SCREEN_UV * resolution;
                vec2 outside = max(interior.xy-p,p-interior.zw);
                float d = max(outside.x,outside.y);
                COLOR = d>=0.0 && d<border ? texel : vec4(stopped(texel.rgb),texel.a);
            } else {
                COLOR = vec4(wave(SCREEN_UV),texel.a);
            }
        }
        """;
}
