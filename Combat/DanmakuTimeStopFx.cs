using Godot;
using MegaCrit.Sts2.Core.Nodes;

namespace BBT_STR.Combat;

/// <summary>One outward wave. The negative follows its leading edge, leaving the
/// field readable well before the first input frame. CyanView is drawn above it.</summary>
internal static class DanmakuTimeStopFx
{
    internal const float IntroSeconds = 0.25f;
    private static Session Data => SoulSimulation.State<Session>();
    private static readonly Lazy<Shader> Wave = new(() => new Shader { Code = ShaderCode });
    private sealed class Session
    {
        internal ColorRect? Screen;
        internal ShaderMaterial? Material;
        internal Vector2 Origin;
        internal float Elapsed;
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
        Tick(0, false);
    }

    internal static void Tick(float dt, bool blocked)
    {
        var data = Data;
        if (data.Screen is not { } screen || !GodotObject.IsInstanceValid(screen)) return;
        screen.Visible = !blocked;
        if (blocked) return;
        var size = screen.GetViewportRect().Size;
        if (size.X < 1 || size.Y < 1) return;
        if (screen.Size != size)
        {
            screen.Size = size;
            var origin = screen.GetGlobalTransformWithCanvas().AffineInverse() * data.Origin;
            data.Material!.SetShaderParameter("origin", origin / size);
            data.Material.SetShaderParameter("aspect", size.X / size.Y);
        }
        data.Elapsed += dt;
        if (data.Elapsed <= IntroSeconds)
            data.Material!.SetShaderParameter("progress", data.Elapsed / IntroSeconds);
    }

    internal static void EnterHoldGray() => Data.Material?.SetShaderParameter("progress", 1f);

    internal static void End()
    {
        if (Data.Screen is { } screen && GodotObject.IsInstanceValid(screen))
        {
            screen.Hide();
            screen.QueueFree();
        }
        Data.Screen = null;
        Data.Material = null;
    }

    private const string ShaderCode = """
        shader_type canvas_item;
        render_mode unshaded;
        uniform sampler2D scene : hint_screen_texture, repeat_disable, filter_linear;
        uniform vec2 origin;
        uniform float aspect = 1.77778;
        uniform float progress = 0.0;

        vec3 still(vec3 rgb, vec2 uv) {
            float v = dot(rgb, vec3(0.265, 0.65, 0.085));
            // The black frame stays black. Keep bright bullets distinct from faint debris.
            vec3 silver = mix(vec3(0.60,0.74,0.84), vec3(0.96,0.99,1.0), smoothstep(0.36,0.96,v));
            float edge = smoothstep(0.2,0.78,length(uv - 0.5));
            return vec3(0.008,0.023,0.048) + silver * v * (1.0 - edge * 0.35);
        }
        void fragment() {
            vec2 uv = SCREEN_UV;
            vec2 ratio = vec2(aspect,1.0);
            vec2 rel = (uv - origin) * ratio;
            float d = length(rel);
            float time = progress;
            if (time >= 0.999) {
                vec4 pixel = texture(scene,uv);
                COLOR = vec4(still(pixel.rgb,uv),pixel.a);
            } else {
                vec2 ray = rel / max(d,0.001) / ratio;
                float corner = length(max(origin,1.0-origin) * ratio);
                float front = (corner + 0.18) * pow(time,1.52);
                float x = front - d;
                float wave = exp(-abs(x) * 18.0);
                float wake = smoothstep(-0.02,0.017,x);
                float after = smoothstep(0.04,0.32,x) * smoothstep(0.18,0.75,time);
                float final_mix = max(after,smoothstep(0.75,1.0,time));
                float disp = (sin(91.0*x) - 0.78) * wave * 0.021 * (1.0 - final_mix);
                vec2 sample_at = uv + ray * disp;
                vec2 prism = ray * wave * 0.009;
                vec4 pixel = texture(scene,sample_at);
                vec3 raw = pixel.rgb;
                raw.r = texture(scene,sample_at+prism).r;
                raw.b = texture(scene,sample_at-prism).b;
                vec3 neg = clamp(1.0 - raw.bgr * 1.23, 0.0, 1.0) * vec3(0.60,0.94,1.0);
                float echo = exp(-abs(x-0.046)*208.0) * 0.65;
                float crest = exp(-abs(x)*164.0);
                vec3 frozen = mix(neg,still(raw,uv),final_mix);
                vec3 col = mix(raw,frozen,wake);
                col += vec3(0.4,0.97,1.0) * (echo + crest + wave*0.16) * (1.0 - final_mix);
                COLOR = vec4(col,pixel.a);
            }
        }
        """;
}
