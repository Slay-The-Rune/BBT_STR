using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// 雾菇 id=28 d≥1 的框外浓雾。程序雾底上叠三层原版 <c>fog_sheet_2</c> 云，再加一排随雾线起落的云顶；
/// 全部雾片共用一套遮罩着色器，按战斗框外沿挖洞，雾线自下而上涨满、结束时向下退去。
/// 方向提示的绿光从屏幕对应边缘向内扩散，水波和光晕均以视口定位。
/// 只做表现：由招式逐帧推进，时停与死亡演出期间随招式一起停。
/// </summary>
internal sealed class DanmakuFogmogVeil : IDisposable
{
    private const string FogSheetPath = "res://images/vfx/fog_sheet_2.png";
    private const int FogSheetFrames = 7;
    private const string RipplePathFormat =
        "res://BBT_STR/images/danmaku/vfx/ripple_rgba_frames/rgba_white_alpha/frame_{0:0000}.png";
    private const int RippleFrameCount = 9;
    // 原素材每帧 120 ms；方向提示将九帧压进当前节拍的提示窗，避免快连击余辉堆叠。
    private const float RippleSourceWidth = 557f;
    // 水波从素材底边中点向上扩散，首帧弧底约在 y=306。
    private static readonly Vector2 RipplePivot = new(278.5f, 306f);

    /// <summary>框外沿一圈压暗带的宽度；雾在这里已完全不透明。</summary>
    internal const float HoleFeather = 46f;
    /// <summary>框外沿雾气卷边的最大外扩量，只向框外推，不会盖到框。</summary>
    internal const float HoleCurl = 14f;

    private const float FrontSoft = 90f;
    private const float FrontAmp = 110f;

    private static readonly Color CueGreen = new(0.3f, 1f, 0.42f);
    private static readonly Color BaseColor = new(0.35f, 0.335f, 0.42f);
    private static readonly Color BandColor = new(0.8f, 0.79f, 0.87f, 0.92f);
    private static readonly Color PuffColor = new(0.82f, 0.81f, 0.89f, 0.62f);

    private readonly record struct Layer(Vector2 Cell, float MinScale, float MaxScale, Color Color, float Speed, float Rise);

    private static readonly Layer[] Layers =
    [
        new(new Vector2(430f, 250f), 2.6f, 3.4f, new Color(0.45f, 0.44f, 0.53f, 0.85f), -7f, 150f),
        new(new Vector2(360f, 210f), 1.8f, 2.5f, new Color(0.6f, 0.59f, 0.68f, 0.6f), 13f, 210f),
        new(new Vector2(540f, 320f), 1.3f, 1.9f, new Color(0.78f, 0.77f, 0.86f, 0.4f), -22f, 270f),
    ];

    private const string ShaderCode = """
        shader_type canvas_item;

        uniform vec4 box_rect = vec4(0.0);
        uniform float hole_margin = 3.0;
        uniform float hole_feather = 36.0;
        uniform float hole_curl = 14.0;
        uniform float use_hole = 1.0;
        uniform float front_y = -100000.0;
        uniform float front_soft = 90.0;
        uniform float front_amp = 110.0;
        uniform float use_front = 1.0;
        uniform float procedural = 0.0;
        uniform float sheet_frames = 0.0;
        uniform float time = 0.0;
        uniform float breath = 0.0;
        uniform float pulse = 0.0;
        uniform float fade = 1.0;
        uniform vec4 view_rect = vec4(0.0, 0.0, 1920.0, 1080.0);
        uniform vec4 glow_color : source_color = vec4(0.3, 1.0, 0.42, 1.0);
        uniform vec4 glow0 = vec4(0.0);
        uniform vec4 glow1 = vec4(0.0);
        uniform vec4 glow2 = vec4(0.0);
        uniform vec4 glow3 = vec4(0.0);
        uniform vec4 push0 = vec4(0.0);
        uniform vec4 push1 = vec4(0.0);
        uniform vec4 push2 = vec4(0.0);
        uniform vec4 push3 = vec4(0.0);

        varying vec2 world;

        void vertex() {
            world = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy;
        }

        float hash(vec2 p) {
            vec2 q = fract(p * vec2(123.34, 456.21));
            q += dot(q, q + 45.32);
            return fract(q.x * q.y);
        }

        float vnoise(vec2 p) {
            vec2 i = floor(p);
            vec2 f = fract(p);
            vec2 u = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x),
                mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x), u.y);
        }

        float fbm(vec2 p) {
            float v = 0.0;
            float a = 0.5;
            vec2 q = p;
            for (int k = 0; k < 4; k++) {
                v += a * vnoise(q);
                q = q * 2.03 + vec2(17.0, 9.0);
                a *= 0.5;
            }
            return v;
        }

        float box_sdf(vec2 p) {
            vec2 half_size = box_rect.zw * 0.5;
            vec2 d = abs(p - (box_rect.xy + half_size)) - half_size;
            return length(max(d, vec2(0.0))) + min(max(d.x, d.y), 0.0);
        }

        float disk(vec4 s, vec2 p) {
            return s.w * (1.0 - smoothstep(0.0, max(s.z, 1.0), distance(p, s.xy)));
        }

        void fragment() {
            vec4 c = texture(TEXTURE, UV) * COLOR;
            if (procedural > 0.5) {
                vec2 q = world * 0.0035;
                float n = fbm(q + vec2(time * 0.03, -time * 0.018));
                float m = fbm(q * 2.7 - vec2(time * 0.05, time * 0.012));
                c.rgb *= 0.78 + 0.42 * n + 0.16 * (m - 0.5);
                vec2 v = (world - view_rect.xy) / max(view_rect.zw, vec2(1.0)) - 0.5;
                c.rgb *= 1.0 - 0.5 * dot(v, v);
            }
            if (sheet_frames > 0.5) {
                // 原版云图每帧底边是平的；按帧内纵向位置收掉底边，叠多层时不显出贴图印子。
                float fv = fract(UV.y * sheet_frames);
                c.a *= smoothstep(0.0, 0.12, fv) * (1.0 - smoothstep(0.5, 0.97, fv));
            }
            float alpha = c.a * fade;
            if (use_front > 0.5) {
                float e = vnoise(vec2(world.x * 0.006 + time * 0.35, time * 0.2)) - 0.5;
                float e2 = vnoise(vec2(world.x * 0.019 - time * 0.6, 3.0)) - 0.5;
                float edge = front_y + e * front_amp + e2 * front_amp * 0.35;
                alpha *= smoothstep(edge - front_soft * 0.35, edge + front_soft, world.y);
            }
            if (use_hole > 0.5) {
                // 洞口只留几像素抗锯齿；靠框一圈雾压暗而不变透明，框外的身体在破雾前看不见。
                float curl = vnoise(world * 0.03 + vec2(time * 0.6, -time * 0.45));
                float d = box_sdf(world) - curl * hole_curl;
                alpha *= smoothstep(hole_margin, hole_margin + 3.0, d);
                c.rgb *= mix(0.18, 1.0, smoothstep(hole_margin, hole_margin + hole_feather, d));
            }
            float pushed = max(max(disk(push0, world), disk(push1, world)), max(disk(push2, world), disk(push3, world)));
            float g = max(max(disk(glow0, world), disk(glow1, world)), max(disk(glow2, world), disk(glow3, world)));
            alpha *= 1.0 - clamp(pushed, 0.0, 1.0);
            c.rgb *= 1.0 - 0.3 * breath + 0.12 * pulse;
            c.rgb = mix(c.rgb, glow_color.rgb * (0.7 + 0.5 * g), clamp(g * 0.75, 0.0, 0.85));
            COLOR = vec4(c.rgb, alpha);
        }
        """;

    private const string RippleShaderCode = """
        shader_type canvas_item;

        uniform vec4 box_rect = vec4(0.0);

        varying vec2 world;

        void vertex() {
            world = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy;
        }

        float box_sdf(vec2 p) {
            vec2 half_size = box_rect.zw * 0.5;
            vec2 d = abs(p - (box_rect.xy + half_size)) - half_size;
            return length(max(d, vec2(0.0))) + min(max(d.x, d.y), 0.0);
        }

        void fragment() {
            // 直通 alpha 的纯白水波：乘色后，波峰再往白里提一点，读得出亮环。
            float a = texture(TEXTURE, UV).a;
            vec3 col = mix(COLOR.rgb, vec3(1.0), smoothstep(0.7, 1.0, a) * 0.55);
            COLOR = vec4(col, a * COLOR.a * smoothstep(0.0, 3.0, box_sdf(world)));
        }
        """;

    private static readonly StringName BoxRect = "box_rect";
    private static readonly StringName FrontYParam = "front_y";
    private static readonly StringName Time = "time";
    private static readonly StringName Breath = "breath";
    private static readonly StringName Pulse = "pulse";
    private static readonly StringName Fade = "fade";
    private static readonly StringName ViewRect = "view_rect";
    private static readonly StringName[] GlowNames = ["glow0", "glow1", "glow2", "glow3"];
    private static readonly StringName[] PushNames = ["push0", "push1", "push2", "push3"];

    private static Shader? _shader;
    private static Shader? _rippleShader;
    private static AtlasTexture?[]? _fogFrames;
    private static Texture2D?[]? _rippleFrames;
    private static bool _rippleWarned;

    private sealed class Cloud
    {
        internal required Sprite2D Sprite { get; init; }
        internal Vector2 Home;
        internal float Speed;
        internal float Rise;
        internal float BobAmp;
        internal float BobFreq;
        internal float Phase;
        internal Vector2 Scale;
        internal float Margin;
    }

    private sealed class Wisp
    {
        internal required Sprite2D Sprite { get; init; }
        internal Vector2 Velocity;
        internal float Age;
        internal float Lifetime;
        internal Vector2 Scale;
        internal float Spin;
    }

    private sealed class Ripple
    {
        internal required Sprite2D Sprite { get; init; }
        internal float Age;
        internal float Lifetime;
    }

    private sealed class EdgeLight
    {
        internal required CanvasItem Item { get; init; }
        internal float Age;
        internal float Lifetime;
        internal float Peak;
    }

    private struct Glow
    {
        internal Vector2 At;
        internal float Radius;
        internal float Age;
        internal float Lifetime;
        internal bool Live;
    }

    private readonly DanmakuArena _arena;
    private readonly Node2D _root;
    private readonly ColorRect _base;
    private readonly ShaderMaterial _baseMaterial;
    private readonly ShaderMaterial _cloudMaterial;
    private readonly ShaderMaterial _bandMaterial;
    private readonly ShaderMaterial _puffMaterial;
    private readonly ShaderMaterial _rippleMaterial;
    private readonly ShaderMaterial[] _veilMaterials;
    private readonly CanvasItemMaterial _additive = new() { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    private readonly List<Cloud> _clouds = [];
    private readonly List<Cloud> _band = [];
    private readonly List<Wisp> _puffs = [];
    private readonly List<Ripple> _ripples = [];
    private readonly List<EdgeLight> _edgeLights = [];
    private readonly Glow[] _glows = new Glow[4];
    private readonly Vector4[] _push = new Vector4[4];
    private readonly RandomNumberGenerator _rng = new();
    private int _nextGlow;
    private float _time;
    private float _front;
    private float _frontFrom;
    private float _frontTo;
    private float _frontClock;
    private float _frontSeconds;
    private bool _frontEaseIn;
    private float _breath;
    private float _breathHeld = -1f;
    private float _pulse;
    private float _fade = 1f;
    private Rect2 _view;
    private Rect2 _box;
    private bool _disposed;

    internal DanmakuFogmogVeil(DanmakuArena arena)
    {
        _arena = arena;
        _rng.Randomize();
        _shader ??= new Shader { Code = ShaderCode };
        _rippleShader ??= new Shader { Code = RippleShaderCode };

        _root = new Node2D
        {
            Name = "FogmogVeil",
            TopLevel = true,
            ZAsRelative = false,
            // 雾菇演出身体是绝对 z=80；雾必须盖住藏在框外的身体。
            ZIndex = 90,
        };
        var parent = arena.Node.GetParent() ?? arena.Node;
        parent.AddChildSafely(_root);

        _baseMaterial = CreateVeilMaterial(procedural: true, hole: true, front: true);
        _cloudMaterial = CreateVeilMaterial(procedural: false, hole: true, front: true);
        _bandMaterial = CreateVeilMaterial(procedural: false, hole: true, front: false);
        _puffMaterial = CreateVeilMaterial(procedural: false, hole: false, front: false);
        _veilMaterials = [_baseMaterial, _cloudMaterial, _bandMaterial, _puffMaterial];
        _rippleMaterial = new ShaderMaterial { Shader = _rippleShader };

        RefreshGeometry();
        _base = new ColorRect
        {
            Name = "FogBase",
            Color = BaseColor,
            Material = _baseMaterial,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 0,
        };
        _root.AddChildSafely(_base);
        PlaceBase();
        BuildClouds();
        ApplyUniforms();
    }

    internal void Rise(float seconds) => MoveFront(1f, seconds, easeIn: false);

    internal void Recede(float seconds) => MoveFront(0f, seconds, easeIn: true);

    /// <summary>lead_in 期间雾慢慢压暗；松手后迅速回亮，正好接上第一撞。</summary>
    internal void HoldBreath(float amount) => _breathHeld = Mathf.Clamp(amount, 0f, 1f);

    internal void ReleaseBreath() => _breathHeld = -1f;

    /// <summary>每声方向提示都让整片雾轻轻一亮，不带方向，只给节奏。</summary>
    internal void Beat() => _pulse = 1f;

    internal void FadeOut(float amount) => _fade = Mathf.Clamp(1f - amount, 0f, 1f);

    /// <summary>攻击者顶开雾的位置。<paramref name="slot"/> 取 0～3，强度 0 即撤销。</summary>
    internal void SetPush(int slot, Vector2 global, float radius, float strength)
    {
        if ((uint)slot >= _push.Length)
            return;
        _push[slot] = strength <= 0.001f ? Vector4.Zero : new Vector4(global.X, global.Y, radius, strength);
    }

    internal void ClearPushes()
    {
        for (var i = 0; i < _push.Length; i++)
            _push[i] = Vector4.Zero;
    }

    /// <summary>方向提示的绿光：在屏幕对应边缘亮起，水波与渐变向屏幕内扩散。</summary>
    internal void Cue(Vector2 direction, float interval)
    {
        if (_disposed || !GodotObject.IsInstanceValid(_root))
            return;
        RefreshGeometry();
        var lifetime = Mathf.Clamp(interval * 0.8f, 0.24f, 0.65f);
        var shortSide = Mathf.Min(_view.Size.X, _view.Size.Y);
        var thickness = shortSide * (8f / 1080f);
        var center = _view.GetCenter();
        var half = _view.Size * 0.5f;
        var axisHalf = Mathf.Abs(direction.X) > 0.5f ? half.X : half.Y;
        var side = Mathf.Abs(direction.X) > 0.5f ? _view.Size.Y : _view.Size.X;
        var edge = center + direction * axisHalf;

        // 素材向给定方向扩散；从屏幕边缘发出时朝内，避免水波落到屏幕外。
        SpawnRipple(edge, -direction, side, lifetime);

        _glows[_nextGlow] = new Glow { At = edge, Radius = shortSide * 0.4f, Lifetime = lifetime, Live = true };
        _nextGlow = (_nextGlow + 1) % _glows.Length;

        var strip = direction switch
        {
            { Y: < -0.5f } => new Rect2(_view.Position, new Vector2(_view.Size.X, thickness)),
            { Y: > 0.5f } => new Rect2(new Vector2(_view.Position.X, _view.End.Y - thickness), new Vector2(_view.Size.X, thickness)),
            { X: < -0.5f } => new Rect2(_view.Position, new Vector2(thickness, _view.Size.Y)),
            _ => new Rect2(new Vector2(_view.End.X - thickness, _view.Position.Y), new Vector2(thickness, _view.Size.Y)),
        };
        var frame = new ColorRect
        {
            Name = "CueScreenEdge",
            Color = CueGreen,
            Position = strip.Position,
            Size = strip.Size,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 8,
        };
        _root.AddChildSafely(frame);
        _edgeLights.Add(new EdgeLight { Item = frame, Lifetime = lifetime, Peak = 1f });

        var depth = shortSide * 0.16f;
        var inner = direction switch
        {
            { Y: < -0.5f } => new Rect2(_view.Position + new Vector2(thickness, thickness), new Vector2(_view.Size.X - thickness * 2f, depth)),
            { Y: > 0.5f } => new Rect2(new Vector2(_view.Position.X + thickness, _view.End.Y - thickness - depth), new Vector2(_view.Size.X - thickness * 2f, depth)),
            { X: < -0.5f } => new Rect2(_view.Position + new Vector2(thickness, thickness), new Vector2(depth, _view.Size.Y - thickness * 2f)),
            _ => new Rect2(new Vector2(_view.End.X - thickness - depth, _view.Position.Y + thickness), new Vector2(depth, _view.Size.Y - thickness * 2f)),
        };
        var from = new Vector2(0.5f, 0.5f) - direction * 0.5f;
        var gradient = new GradientTexture2D
        {
            Width = 32,
            Height = 32,
            Fill = GradientTexture2D.FillEnum.Linear,
            // 渐变从屏幕边缘向内衰减。
            FillFrom = new Vector2(0.5f, 0.5f) + direction * 0.5f,
            FillTo = from,
            Gradient = new Gradient
            {
                Offsets = [0f, 0.35f, 1f],
                Colors = [CueGreen with { A = 0.55f }, CueGreen with { A = 0.16f }, CueGreen with { A = 0f }],
            },
        };
        var spill = new TextureRect
        {
            Name = "CueScreenGlow",
            Texture = gradient,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Position = inner.Position,
            Size = inner.Size,
            Material = _additive,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 7,
        };
        _root.AddChildSafely(spill);
        _edgeLights.Add(new EdgeLight { Item = spill, Lifetime = lifetime, Peak = 1f });
    }

    /// <summary>身体破雾而出 / 退回雾里时，在框边带出几缕雾丝。</summary>
    internal void Puff(Vector2 global, Vector2 outward, float strength = 1f)
    {
        if (_disposed || FogFrames() is not { } frames || !GodotObject.IsInstanceValid(_root))
            return;
        var tangent = new Vector2(-outward.Y, outward.X);
        var count = Mathf.Max(2, Mathf.RoundToInt(7f * strength));
        for (var i = 0; i < count; i++)
        {
            var frame = frames[_rng.RandiRange(0, FogSheetFrames - 1)];
            if (frame == null)
                continue;
            var side = i % 2 == 0 ? -1f : 1f;
            var scale = _rng.RandfRange(0.42f, 0.78f) * Mathf.Lerp(0.7f, 1f, strength);
            var sprite = new Sprite2D
            {
                Name = "FogPuff",
                Texture = frame,
                Position = global + tangent * _rng.RandfRange(-46f, 46f) + outward * _rng.RandfRange(-6f, 22f),
                Scale = Vector2.One * scale,
                FlipH = _rng.Randf() < 0.5f,
                Rotation = _rng.RandfRange(-0.25f, 0.25f) + outward.Angle() + Mathf.Pi * 0.5f,
                Modulate = PuffColor with { A = PuffColor.A * strength },
                Material = _puffMaterial,
                ZIndex = 6,
            };
            _root.AddChildSafely(sprite);
            _puffs.Add(new Wisp
            {
                Sprite = sprite,
                Velocity = tangent * side * _rng.RandfRange(70f, 190f) * strength
                    + outward * _rng.RandfRange(-30f, 70f),
                Lifetime = _rng.RandfRange(0.45f, 0.75f),
                Scale = sprite.Scale,
                Spin = _rng.RandfRange(-0.6f, 0.6f),
            });
        }
    }

    internal void Advance(float delta)
    {
        if (_disposed || !GodotObject.IsInstanceValid(_root))
            return;
        _time += delta;
        RefreshGeometry();
        PlaceBase();

        if (_frontClock < _frontSeconds)
        {
            _frontClock = Mathf.Min(_frontSeconds, _frontClock + delta);
            var t = _frontSeconds <= 0f ? 1f : _frontClock / _frontSeconds;
            var eased = _frontEaseIn ? t * t * t : 1f - Mathf.Pow(1f - t, 3f);
            _front = Mathf.Lerp(_frontFrom, _frontTo, eased);
        }

        var breathTarget = _breathHeld >= 0f ? _breathHeld : 0f;
        _breath = Mathf.MoveToward(_breath, breathTarget, delta * (_breathHeld >= 0f ? 6f : 4.5f));
        _pulse = Mathf.Max(0f, _pulse - delta * 3.2f);

        AdvanceClouds();
        AdvancePuffs(delta);
        AdvanceRipples(delta);
        AdvanceEdgeLights(delta);
        for (var i = 0; i < _glows.Length; i++)
        {
            if (!_glows[i].Live)
                continue;
            _glows[i].Age += delta;
            if (_glows[i].Age >= _glows[i].Lifetime)
                _glows[i].Live = false;
        }
        ApplyUniforms();
    }

    private void MoveFront(float target, float seconds, bool easeIn)
    {
        _frontFrom = _front;
        _frontTo = target;
        _frontClock = 0f;
        _frontSeconds = Mathf.Max(0.0001f, seconds);
        _frontEaseIn = easeIn;
    }

    private float FrontY()
    {
        var bottom = _view.End.Y + FrontAmp + FrontSoft + 20f;
        var top = _view.Position.Y - FrontAmp - FrontSoft - 60f;
        return Mathf.Lerp(bottom, top, _front);
    }

    private void RefreshGeometry()
    {
        if (!_root.IsInsideTree() || !GodotObject.IsInstanceValid(_arena.Interior) || !_arena.Interior.IsInsideTree())
            return;
        _view = _root.GetViewportRect();
        var xf = _arena.Interior.GetGlobalTransformWithCanvas();
        var scale = xf.Scale.Abs();
        var grow = _arena.CurrentFrameThickness * scale;
        _box = new Rect2(xf.Origin - grow, _arena.Interior.Size * scale + grow * 2f);
    }

    private void PlaceBase()
    {
        if (!GodotObject.IsInstanceValid(_base))
            return;
        var margin = new Vector2(80f, 80f);
        _base.Position = _view.Position - margin;
        _base.Size = _view.Size + margin * 2f;
    }

    private void BuildClouds()
    {
        if (FogFrames() is not { } frames)
        {
            MainFile.Logger.Warn($"雾菇浓雾缺少原版云图 {FogSheetPath}，只显示程序雾底。");
            return;
        }

        for (var layer = 0; layer < Layers.Length; layer++)
        {
            var spec = Layers[layer];
            var area = _view.Grow(120f);
            var cols = Mathf.CeilToInt(area.Size.X / spec.Cell.X);
            var rows = Mathf.CeilToInt(area.Size.Y / spec.Cell.Y);
            for (var row = 0; row < rows; row++)
            for (var col = 0; col < cols; col++)
            {
                var scale = _rng.RandfRange(spec.MinScale, spec.MaxScale);
                var size = new Vector2(252f, 100f) * scale;
                var home = area.Position + new Vector2((col + 0.5f) * spec.Cell.X, (row + 0.5f) * spec.Cell.Y)
                    + new Vector2(_rng.RandfRange(-0.42f, 0.42f) * spec.Cell.X, _rng.RandfRange(-0.42f, 0.42f) * spec.Cell.Y);
                // 整片落在框内的云只会被遮罩吃掉，不必生成。
                if (_box.Encloses(new Rect2(home - size * 0.5f, size)))
                    continue;
                _clouds.Add(CreateCloud(frames, home, scale, spec.Color, spec.Speed * _rng.RandfRange(0.75f, 1.25f),
                    spec.Rise, _cloudMaterial, 1 + layer));
            }
        }

        var bandCount = Mathf.CeilToInt(_view.Size.X / 220f) + 3;
        for (var i = 0; i < bandCount; i++)
        {
            var scale = _rng.RandfRange(2.0f, 2.8f);
            var home = new Vector2(_view.Position.X - 160f + i * 220f + _rng.RandfRange(-50f, 50f), _rng.RandfRange(-28f, 28f));
            _band.Add(CreateCloud(frames, home, scale, BandColor, _rng.RandfRange(-18f, 18f), 0f, _bandMaterial, 5));
        }
    }

    private Cloud CreateCloud(AtlasTexture?[] frames, Vector2 home, float scale, Color color, float speed, float rise,
        ShaderMaterial material, int z)
    {
        var sprite = new Sprite2D
        {
            Name = "FogCloud",
            Texture = frames[_rng.RandiRange(0, FogSheetFrames - 1)],
            Scale = Vector2.One * scale,
            FlipH = _rng.Randf() < 0.5f,
            Modulate = color with { A = color.A * _rng.RandfRange(0.8f, 1.1f) },
            Material = material,
            ZIndex = z,
        };
        _root.AddChildSafely(sprite);
        return new Cloud
        {
            Sprite = sprite,
            Home = home,
            Speed = speed,
            Rise = rise,
            BobAmp = _rng.RandfRange(5f, 14f),
            BobFreq = _rng.RandfRange(0.25f, 0.55f),
            Phase = _rng.RandfRange(0f, Mathf.Tau),
            Scale = sprite.Scale,
            Margin = 252f * scale * 0.5f + 40f,
        };
    }

    private void AdvanceClouds()
    {
        var settle = Mathf.SmoothStep(0f, 1f, _front);
        foreach (var cloud in _clouds)
        {
            if (!GodotObject.IsInstanceValid(cloud.Sprite))
                continue;
            cloud.Sprite.Position = new Vector2(
                Wrap(cloud.Home.X + cloud.Speed * _time, cloud.Margin),
                cloud.Home.Y + Mathf.Sin(_time * cloud.BobFreq + cloud.Phase) * cloud.BobAmp
                    + cloud.Rise * (1f - settle));
            var puff = 1f + 0.035f * Mathf.Sin(_time * 0.4f + cloud.Phase) + 0.12f * (1f - settle);
            cloud.Sprite.Scale = cloud.Scale * puff;
        }

        // 云顶只在雾线行进时可见；满屏后它已越过屏幕上沿。
        var frontY = FrontY();
        var crest = Mathf.Sqrt(Mathf.Max(0f, Mathf.Sin(Mathf.Pi * Mathf.Clamp(_front, 0f, 1f))));
        foreach (var cloud in _band)
        {
            if (!GodotObject.IsInstanceValid(cloud.Sprite))
                continue;
            cloud.Sprite.Position = new Vector2(
                Wrap(cloud.Home.X + cloud.Speed * _time, cloud.Margin),
                frontY + 34f + cloud.Home.Y + Mathf.Sin(_time * cloud.BobFreq * 2f + cloud.Phase) * cloud.BobAmp);
            cloud.Sprite.Scale = cloud.Scale * (1f + 0.06f * Mathf.Sin(_time * 1.3f + cloud.Phase));
            cloud.Sprite.Modulate = cloud.Sprite.Modulate with { A = BandColor.A * crest };
        }
    }

    private float Wrap(float x, float margin)
    {
        var left = _view.Position.X - margin;
        var width = _view.Size.X + margin * 2f;
        return left + Mathf.PosMod(x - left, width);
    }

    private void AdvancePuffs(float delta)
    {
        for (var i = _puffs.Count - 1; i >= 0; i--)
        {
            var puff = _puffs[i];
            puff.Age += delta;
            if (!GodotObject.IsInstanceValid(puff.Sprite) || puff.Age >= puff.Lifetime)
            {
                if (GodotObject.IsInstanceValid(puff.Sprite))
                    puff.Sprite.QueueFree();
                _puffs.RemoveAt(i);
                continue;
            }
            var t = puff.Age / puff.Lifetime;
            puff.Velocity *= Mathf.Exp(-3.2f * delta);
            puff.Sprite.Position += puff.Velocity * delta;
            puff.Sprite.Rotation += puff.Spin * delta;
            puff.Sprite.Scale = puff.Scale * Mathf.Lerp(0.8f, 1.7f, 1f - (1f - t) * (1f - t));
            puff.Sprite.Modulate = puff.Sprite.Modulate with
            {
                A = PuffColor.A * Mathf.Min(1f, t * 8f) * (1f - Mathf.SmoothStep(0.25f, 1f, t)),
            };
        }
    }

    private void SpawnRipple(Vector2 edge, Vector2 direction, float side, float lifetime)
    {
        if (RippleFrames() is not { } frames || frames[0] == null)
            return;
        var sprite = new Sprite2D
        {
            Name = "CueRipple",
            Texture = frames[0],
            Centered = false,
            Offset = -RipplePivot,
            Position = edge,
            Rotation = direction.Angle() + Mathf.Pi * 0.5f,
            Scale = Vector2.One * Mathf.Clamp(side * 1.3f / RippleSourceWidth, 0.5f, 1.6f),
            Modulate = CueGreen,
            Material = _rippleMaterial,
            ZIndex = 7,
        };
        _root.AddChildSafely(sprite);
        _ripples.Add(new Ripple { Sprite = sprite, Lifetime = lifetime });
    }

    private void AdvanceRipples(float delta)
    {
        var frames = RippleFrames();
        for (var i = _ripples.Count - 1; i >= 0; i--)
        {
            var ripple = _ripples[i];
            ripple.Age += delta;
            var frame = Mathf.FloorToInt(ripple.Age / ripple.Lifetime * RippleFrameCount);
            if (frames == null || frame >= RippleFrameCount || !GodotObject.IsInstanceValid(ripple.Sprite))
            {
                if (GodotObject.IsInstanceValid(ripple.Sprite))
                    ripple.Sprite.QueueFree();
                _ripples.RemoveAt(i);
                continue;
            }
            ripple.Sprite.Texture = frames[frame];
        }
    }

    private void AdvanceEdgeLights(float delta)
    {
        for (var i = _edgeLights.Count - 1; i >= 0; i--)
        {
            var light = _edgeLights[i];
            light.Age += delta;
            if (!GodotObject.IsInstanceValid(light.Item) || light.Age >= light.Lifetime)
            {
                if (GodotObject.IsInstanceValid(light.Item))
                    light.Item.QueueFree();
                _edgeLights.RemoveAt(i);
                continue;
            }
            var t = light.Age / light.Lifetime;
            light.Item.Modulate = new Color(1f, 1f, 1f, light.Peak * Mathf.Min(1f, t * 14f) * (1f - t) * (1f - t));
        }
    }

    private void ApplyUniforms()
    {
        var frontY = FrontY();
        var box = new Vector4(_box.Position.X, _box.Position.Y, _box.Size.X, _box.Size.Y);
        var view = new Vector4(_view.Position.X, _view.Position.Y, _view.Size.X, _view.Size.Y);
        foreach (var material in _veilMaterials)
        {
            material.SetShaderParameter(BoxRect, box);
            material.SetShaderParameter(Time, _time);
            material.SetShaderParameter(Breath, _breath);
            material.SetShaderParameter(Pulse, _pulse);
            material.SetShaderParameter(Fade, _fade);
            material.SetShaderParameter(ViewRect, view);
            for (var i = 0; i < _glows.Length; i++)
                material.SetShaderParameter(GlowNames[i], GlowUniform(_glows[i]));
            for (var i = 0; i < _push.Length; i++)
                material.SetShaderParameter(PushNames[i], _push[i]);
        }
        _baseMaterial.SetShaderParameter(FrontYParam, frontY);
        _cloudMaterial.SetShaderParameter(FrontYParam, frontY);
        _rippleMaterial.SetShaderParameter(BoxRect, box);
    }

    private static Vector4 GlowUniform(Glow glow)
    {
        if (!glow.Live)
            return Vector4.Zero;
        // 按当前节拍快速亮起、收光，同方向连报也能看清每一拍。
        var t = Mathf.Clamp(glow.Age / glow.Lifetime, 0f, 1f);
        var envelope = Mathf.Min(1f, t * 14f) * (1f - t) * (1f - t);
        return new Vector4(glow.At.X, glow.At.Y, glow.Radius, envelope);
    }

    private static ShaderMaterial CreateVeilMaterial(bool procedural, bool hole, bool front)
    {
        var material = new ShaderMaterial { Shader = _shader };
        material.SetShaderParameter("procedural", procedural ? 1f : 0f);
        material.SetShaderParameter("sheet_frames", procedural ? 0f : FogSheetFrames);
        material.SetShaderParameter("use_hole", hole ? 1f : 0f);
        material.SetShaderParameter("use_front", front ? 1f : 0f);
        material.SetShaderParameter("hole_feather", HoleFeather);
        material.SetShaderParameter("hole_curl", HoleCurl);
        material.SetShaderParameter("front_soft", FrontSoft);
        material.SetShaderParameter("front_amp", FrontAmp);
        material.SetShaderParameter("glow_color", CueGreen);
        return material;
    }

    private static AtlasTexture?[]? FogFrames()
    {
        if (_fogFrames != null && _fogFrames[0] is { } first && GodotObject.IsInstanceValid(first))
            return _fogFrames;
        if (!ResourceLoader.Exists(FogSheetPath) || GD.Load<Texture2D>(FogSheetPath) is not { } sheet)
            return null;
        var frameHeight = sheet.GetSize().Y / FogSheetFrames;
        _fogFrames = new AtlasTexture?[FogSheetFrames];
        for (var i = 0; i < FogSheetFrames; i++)
            _fogFrames[i] = new AtlasTexture
            {
                Atlas = sheet,
                Region = new Rect2(0f, i * frameHeight, sheet.GetSize().X, frameHeight),
            };
        return _fogFrames;
    }

    private static Texture2D?[]? RippleFrames()
    {
        if (_rippleFrames != null && _rippleFrames[0] is { } first && GodotObject.IsInstanceValid(first))
            return _rippleFrames;
        var frames = new Texture2D?[RippleFrameCount];
        for (var i = 0; i < RippleFrameCount; i++)
        {
            var path = string.Format(RipplePathFormat, i + 1);
            frames[i] = ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
        }
        if (frames.Any(frame => frame == null))
        {
            if (!_rippleWarned)
                MainFile.Logger.Warn("雾菇方向绿光缺少水波帧（ripple_rgba_frames/rgba_white_alpha），请重新导出 PCK；暂时只显示屏幕边缘绿光。");
            _rippleWarned = true;
            return null;
        }
        return _rippleFrames = frames;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _clouds.Clear();
        _band.Clear();
        _puffs.Clear();
        _ripples.Clear();
        _edgeLights.Clear();
        if (GodotObject.IsInstanceValid(_root))
            _root.QueueFree();
    }
}
