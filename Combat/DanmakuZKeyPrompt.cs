using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// 黄魂建筑师 CG 的 Z 键提示。蓄力进度由调用方传入：
/// 黄魂传 <see cref="DanmakuYellowSoulGameplay.Charge01"/>，橙魂教学传 <c>chargetimer / 16</c>。
/// 手感常数与 <c>ArchitectYellowCg.Juice</c> 里的提示项一致。
/// </summary>
internal sealed class DanmakuZKeyPrompt
{
    internal const float IdleDelaySec = 2.15f;

    internal const float KeyScale = 0.5f;

    private const float KeyLoopHz = 1.35f;

    private const float KeyLoopApproach = 0.32f;

    private const float KeyLoopRelease = 0.58f;

    private const float KeyPressEchoSec = 0.34f;

    private const float KeyEchoHoldPortion = 0.42f;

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

    private const float KeyImpactAt = 0.72f;

    private const float KeyImpactRearm = 0.4f;

    private const float KeyImpactCooldown = 0.16f;

    private const float PromptPop = 0.05f;

    private const float PromptFadePerSec = 2.8f;

    private const float PromptAppearPerSec = 4.2f;

    private const int KeyPuffCount = 7;

    private const float KeyWaveLife = 0.28f;

    private const float RingPadding = 36f;

    private const float RingFullPulse = 0.045f;

    private const float ChargeInviteSlow = 0.82f;

    private const float ChargeRumblePx = 1.6f;

    private const float ChargeFullRumblePx = 3.4f;

    private const float ChargeFullPulseHz = 22f;

    private const float RumbleDecayPxPerSec = 18f;

    private const float MoteDrag = 2.6f;

    private const float MoteGravity = 70f;

    private const int MoteCap = 72;

    private static readonly Color RingColor = new(1f, 0.86f, 0.22f, 1f);

    private static readonly Color RingTrackColor = new(1f, 0.9f, 0.5f, 0.4f);

    private const string KeyZPath = "res://BBT_STR/images/ui/KeyZ.png";

    private Node2D? _prompt;

    private Sprite2D? _key;

    private Node2D? _arrow;

    private ColorRect? _ring;

    private ShaderMaterial? _keyMaterial;

    private ShaderMaterial? _ringMaterial;

    private float _alpha;

    private bool _retired;

    private float _flash;

    private float _glow;

    private float _cuePress;

    private float _cuePressVel;

    private float _cueArrow;

    private float _cueArrowVel;

    private bool _cueImpactArmed = true;

    private float _impactCooldown;

    private float _echo;

    private float _rumble;

    private readonly List<Mote> _motes = [];

    private readonly List<Wave> _waves = [];

    private static Texture2D? _disc;

    private static Texture2D? _ringTex;

    private static CanvasItemMaterial? _additive;

    internal bool Retired => _retired;

    internal bool Visible => _prompt is { Visible: true };

    internal Func<Vector2>? Anchor { get; set; }

    internal void Build(Node parent, int zIndex, bool zAsRelative = true)
    {
        _prompt = new Node2D
        {
            Name = "DanmakuZPrompt",
            ZIndex = zIndex,
            ZAsRelative = zAsRelative,
            Visible = false,
        };
        parent.AddChildSafely(_prompt);

        var keyTex = LoadKeyZ();
        _keyMaterial = new ShaderMaterial { Shader = KeyPressShader };
        _keyMaterial.SetShaderParameter("press", 0f);
        _keyMaterial.SetShaderParameter("cap_end", 32f / 95f);
        _keyMaterial.SetShaderParameter("travel", 14f / 95f);
        _keyMaterial.SetShaderParameter("flash", 0f);
        _keyMaterial.SetShaderParameter("glow", 0f);
        _key = new Sprite2D
        {
            Texture = keyTex,
            Centered = true,
            Scale = Vector2.One * KeyScale,
            Material = _keyMaterial,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        _prompt.AddChild(_key);

        _arrow = new Node2D { Name = "ZArrow", Position = new Vector2(0f, -40f) };
        _arrow.AddChild(new Polygon2D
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
        _arrow.AddChild(new Polygon2D
        {
            Color = Colors.White,
            Polygon =
            [
                new Vector2(0f, 16f),
                new Vector2(-11f, 1f),
                new Vector2(11f, 1f),
            ],
        });
        _prompt.AddChild(_arrow);

        _ringMaterial = new ShaderMaterial { Shader = RingShader };
        _ringMaterial.SetShaderParameter("progress", 0f);
        _ringMaterial.SetShaderParameter("glow", 0f);
        _ringMaterial.SetShaderParameter("ring_color", RingColor);
        _ringMaterial.SetShaderParameter("track_color", RingTrackColor);
        var ringSize = 95f * KeyScale + RingPadding;
        _ring = new ColorRect
        {
            Size = new Vector2(ringSize, ringSize),
            Position = new Vector2(-ringSize, -ringSize) * 0.5f,
            PivotOffset = new Vector2(ringSize, ringSize) * 0.5f,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Material = _ringMaterial,
            Visible = false,
            ZIndex = -1,
        };
        _prompt.AddChild(_ring);
    }

    internal void Tick(
        float dt,
        float clock,
        bool idle,
        bool charge,
        bool fading,
        bool pressedEdge,
        bool allowEcho,
        float charge01,
        bool shootHeld,
        bool released)
    {
        if (_prompt == null || _key == null || _arrow == null)
            return;

        TickBursts(dt);
        _flash = Mathf.MoveToward(_flash, 0f, dt * KeyFlashDecay);
        _impactCooldown = Mathf.Max(0f, _impactCooldown - dt);
        if (_echo > 0f)
            _echo = Mathf.Max(0f, _echo - dt);

        if (_retired)
        {
            _prompt.Visible = false;
            return;
        }

        if (released && _alpha <= 0.001f)
        {
            Retire();
            return;
        }

        if (pressedEdge && allowEcho && !fading && !released && _prompt.Visible)
            _echo = KeyPressEchoSec;

        var echoing = _echo > 0f;
        var show = idle || charge || fading || echoing;
        if (!show)
        {
            _prompt.Visible = false;
            _prompt.Scale = Vector2.One;
            _cuePress = 0f;
            _cuePressVel = 0f;
            _cueArrow = 0f;
            _cueArrowVel = 0f;
            _cueImpactArmed = true;
            _rumble = 0f;
            return;
        }

        _prompt.Visible = true;
        if (pressedEdge && !fading && !released)
        {
            _cuePressVel = Mathf.Max(_cuePressVel, KeyTapKick);
            _cueArrowVel = Mathf.Max(_cueArrowVel, ArrowTapKick);
            OnKeyImpact();
        }

        if (fading || released)
        {
            _alpha = Mathf.MoveToward(_alpha, 0f, dt * PromptFadePerSec);
            _prompt.Modulate = Colors.White with { A = _alpha };
            if (_alpha <= 0.001f)
            {
                Retire();
                return;
            }

            Place(clock);
            return;
        }

        _alpha = Mathf.MoveToward(_alpha, 1f, dt * PromptAppearPerSec);
        _prompt.Modulate = Colors.White with { A = _alpha };
        if (charge)
            TickCharge(dt, clock, charge01, shootHeld);
        else if (echoing)
            TickEcho(dt);
        else
            TickIdle(dt, clock);

        Place(clock);
    }

    internal void Flash() => _flash = 1f;

    internal void SetOpacity(float alpha)
    {
        if (_retired || _prompt == null)
            return;

        _alpha = Mathf.Clamp(alpha, 0f, 1f);
        _prompt.Modulate = Colors.White with { A = _alpha };
    }

    internal void ResetScale()
    {
        if (_prompt != null && GodotObject.IsInstanceValid(_prompt))
            _prompt.Scale = Vector2.One;
    }

    internal async Task FadeAsync()
    {
        if (_prompt == null || _retired || !_prompt.Visible)
        {
            Retire();
            return;
        }

        var start = _prompt.Modulate.A;
        if (start <= 0.001f)
        {
            Retire();
            return;
        }

        var elapsed = 0f;
        var duration = 0.35f * start;
        while (elapsed < duration)
        {
            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            elapsed += dt;
            if (_prompt != null && !_retired)
                _prompt.Modulate = Colors.White with { A = start * (1f - Mathf.Clamp(elapsed / duration, 0f, 1f)) };
        }

        Retire();
    }

    internal void Retire()
    {
        _retired = true;
        _alpha = 0f;
        if (_prompt == null)
            return;

        _prompt.Visible = false;
        _prompt.Modulate = Colors.White with { A = 0f };
    }

    internal void Free()
    {
        ClearBursts();
        if (_prompt != null && GodotObject.IsInstanceValid(_prompt))
            _prompt.QueueFree();

        _prompt = null;
        _key = null;
        _arrow = null;
        _ring = null;
    }

    private void TickIdle(float dt, float clock)
    {
        if (_ring != null)
            _ring.Visible = false;

        CueLoopTargets(clock * KeyLoopHz, out var pressTarget, out var arrowTarget);
        SpringCue(pressTarget, arrowTarget, dt);
        _glow = Mathf.MoveToward(_glow, 0f, dt * 3f);
        _rumble = 0f;
        PlaceCue(0f, false, clock);
    }

    private void TickEcho(float dt)
    {
        if (_ring != null)
            _ring.Visible = false;

        var u = 1f - Mathf.Clamp(_echo / Mathf.Max(KeyPressEchoSec, 0.001f), 0f, 1f);
        var pressing = u < KeyEchoHoldPortion;
        SpringCue(pressing ? 1f : 0f, pressing ? 1.05f : 0f, dt);
        _rumble = 0f;
        PlaceCue(0f, false, 0f);
    }

    private void TickCharge(float dt, float clock, float charge01, bool shootHeld)
    {
        var charge = Mathf.Clamp(charge01, 0f, 1f);
        if (!shootHeld)
        {
            CueLoopTargets(clock * KeyLoopHz * ChargeInviteSlow, out var pressTarget, out var arrowTarget);
            SpringCue(pressTarget, arrowTarget, dt);
            _glow = 0.12f + 0.08f * Mathf.Sin(clock * 3.2f);
            _rumble = 0f;
            PlaceCue(0f, true, clock);
            return;
        }

        SpringCue(1f, 1f, dt);
        var full = charge >= 0.999f;
        _glow = full
            ? 1f + 0.22f * (0.5f + 0.5f * Mathf.Sin(clock * ChargeFullPulseHz))
            : charge;
        _rumble = full ? ChargeFullRumblePx : charge * ChargeRumblePx;
        PlaceCue(charge, true, clock);
    }

    private static void CueLoopTargets(float phase, out float pressTarget, out float arrowTarget)
    {
        var cycle = Mathf.PosMod(phase, 1f);
        if (cycle < KeyLoopApproach)
        {
            pressTarget = 0f;
            arrowTarget = 1f;
        }
        else if (cycle < KeyLoopRelease)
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

    private void SpringCue(float pressTarget, float arrowTarget, float dt)
    {
        var step = Mathf.Max(dt, 0.0001f);
        _cuePressVel += ((pressTarget - _cuePress) * KeySpring - _cuePressVel * KeyDamp) * step;
        _cuePress += _cuePressVel * step;
        _cueArrowVel += ((arrowTarget - _cueArrow) * ArrowSpring - _cueArrowVel * ArrowDamp) * step;
        _cueArrow += _cueArrowVel * step;
        _cuePress = Mathf.Clamp(_cuePress, -0.2f, 1.35f);
        _cueArrow = Mathf.Clamp(_cueArrow, -0.15f, 1.25f);

        if (_cuePress < KeyImpactRearm)
            _cueImpactArmed = true;

        if (_cueImpactArmed && _cuePress > KeyImpactAt && _cuePressVel > 0f)
        {
            _cueImpactArmed = false;
            OnKeyImpact();
        }
    }

    private void PlaceCue(float progress, bool showRing, float clock)
    {
        var press = _cuePress;
        var clampedPress = Mathf.Clamp(press, 0f, 1f);
        var keyH = 95f * KeyScale;
        var travel = 14f * KeyScale;
        var keyTop = -keyH * 0.5f + travel * clampedPress;
        if (_arrow != null)
        {
            const float tip = 16f;
            var above = keyTop - tip - 18f;
            var onKey = keyTop - tip + 2f;
            var along = Mathf.Clamp(_cueArrow, -0.08f, 1.12f);
            _arrow.Position = new Vector2(0f, Mathf.Lerp(above, onKey, along));
            var hit = Mathf.Clamp((along - 0.72f) / 0.28f, 0f, 1.35f);
            _arrow.Scale = new Vector2(1f + 0.26f * hit, 1f - 0.22f * hit);
            _arrow.Modulate = new Color(1f, 1f - 0.08f * _flash, 1f - 0.25f * _flash, 1f);
        }

        var sx = 1f + KeySquashX * press;
        var sy = 1f - KeySquashY * press;
        if (_cuePressVel < 0f)
        {
            var release = Mathf.Clamp(-_cuePressVel * KeyReleaseStretch, 0f, KeyReleaseMax);
            sy += release;
            sx -= release * 0.5f;
        }

        sx = Mathf.Clamp(sx, 0.84f, 1.22f);
        sy = Mathf.Clamp(sy, 0.74f, 1.28f);
        if (_key != null)
        {
            _key.Scale = new Vector2(sx, sy) * KeyScale;
            _key.Position = new Vector2(0f, KeyDipPx * clampedPress);
        }

        _keyMaterial?.SetShaderParameter("press", clampedPress);
        _keyMaterial?.SetShaderParameter("flash", Mathf.Clamp(_flash, 0f, 1f));
        _keyMaterial?.SetShaderParameter("glow", Mathf.Clamp(_glow, 0f, 1.6f));
        if (_prompt != null)
            _prompt.Scale = Vector2.One * (1f + PromptPop * _flash);

        if (_ring == null)
            return;

        _ring.Visible = showRing;
        var pulse = progress >= 0.999f
            ? 1f + RingFullPulse * Mathf.Sin(clock * ChargeFullPulseHz)
            : 1f;
        _ring.Scale = Vector2.One * pulse;
        _ringMaterial?.SetShaderParameter("progress", Mathf.Clamp(progress, 0f, 1f));
        _ringMaterial?.SetShaderParameter("glow", Mathf.Clamp(_glow, 0f, 1.6f));
    }

    private void Place(float clock)
    {
        if (_prompt == null || Anchor == null)
            return;

        var rumble = _rumble > 0.05f
            ? new Vector2(Mathf.Sin(clock * 92f), Mathf.Cos(clock * 77f)) * _rumble
            : Vector2.Zero;
        _prompt.GlobalPosition = Anchor() + rumble;
    }

    private void OnKeyImpact()
    {
        if (_impactCooldown > 0f || _prompt == null)
            return;

        _impactCooldown = KeyImpactCooldown;
        _flash = 1f;
        SpawnRing(_prompt, Vector2.Zero, 0.26f, 1.55f, KeyWaveLife, new Color(1f, 0.93f, 0.5f, 0.92f));
        for (var i = 0; i < KeyPuffCount; i++)
        {
            var ang = -Mathf.Pi * 0.5f + (float)GD.RandRange(-1.15, 1.15);
            var speed = (float)GD.RandRange(70, 190);
            var life = (float)GD.RandRange(0.16, 0.32);
            SpawnMote(_prompt, Vector2.Zero, Vector2.FromAngle(ang) * speed, life, (float)GD.RandRange(0.28, 0.7), new Color(1f, 0.94f, 0.62f, 0.95f));
        }
    }

    private void SpawnMote(Node parent, Vector2 localPos, Vector2 velocity, float life, float scale, Color tint)
    {
        while (_motes.Count >= MoteCap)
        {
            var old = _motes[0];
            if (old.Node != null && GodotObject.IsInstanceValid(old.Node))
                old.Node.QueueFree();
            _motes.RemoveAt(0);
        }

        var sprite = new Sprite2D
        {
            Texture = DiscTex(),
            Centered = true,
            Position = localPos,
            Scale = Vector2.One * scale,
            Modulate = tint,
            ZIndex = 8,
            Material = AdditiveMat(),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        parent.AddChild(sprite);
        _motes.Add(new Mote
        {
            Node = sprite,
            Vel = velocity,
            Life = life,
            Max = Mathf.Max(life, 0.001f),
            StartScale = scale,
            Tint = tint,
            Spin = (float)GD.RandRange(-7, 7),
        });
    }

    private void SpawnRing(Node parent, Vector2 localPos, float startScale, float endScale, float life, Color tint)
    {
        var sprite = new Sprite2D
        {
            Texture = RingTex(),
            Centered = true,
            Position = localPos,
            Scale = Vector2.One * startScale,
            Modulate = tint,
            ZIndex = 7,
            Material = AdditiveMat(),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        parent.AddChild(sprite);
        _waves.Add(new Wave
        {
            Node = sprite,
            Life = life,
            Max = Mathf.Max(life, 0.001f),
            StartScale = startScale,
            EndScale = endScale,
            Tint = tint,
        });
    }

    private void TickBursts(float dt)
    {
        for (var i = _motes.Count - 1; i >= 0; i--)
        {
            var mote = _motes[i];
            if (mote.Node == null || !GodotObject.IsInstanceValid(mote.Node))
            {
                _motes.RemoveAt(i);
                continue;
            }

            mote.Life -= dt;
            if (mote.Life <= 0f)
            {
                mote.Node.QueueFree();
                _motes.RemoveAt(i);
                continue;
            }

            mote.Vel *= Mathf.Exp(-MoteDrag * dt);
            mote.Vel.Y += MoteGravity * dt;
            mote.Node.Position += mote.Vel * dt;
            mote.Node.Rotation += mote.Spin * dt;
            var u = Mathf.Clamp(mote.Life / mote.Max, 0f, 1f);
            mote.Node.Scale = Vector2.One * Mathf.Lerp(mote.StartScale * 0.2f, mote.StartScale, u);
            mote.Node.Modulate = new Color(mote.Tint.R, mote.Tint.G, mote.Tint.B, mote.Tint.A * u * u);
        }

        for (var i = _waves.Count - 1; i >= 0; i--)
        {
            var wave = _waves[i];
            if (wave.Node == null || !GodotObject.IsInstanceValid(wave.Node))
            {
                _waves.RemoveAt(i);
                continue;
            }

            wave.Life -= dt;
            if (wave.Life <= 0f)
            {
                wave.Node.QueueFree();
                _waves.RemoveAt(i);
                continue;
            }

            var u = 1f - Mathf.Clamp(wave.Life / wave.Max, 0f, 1f);
            var eased = 1f - Mathf.Pow(1f - u, 3f);
            wave.Node.Scale = Vector2.One * Mathf.Lerp(wave.StartScale, wave.EndScale, eased);
            var fade = (1f - u) * (1f - u);
            wave.Node.Modulate = new Color(wave.Tint.R, wave.Tint.G, wave.Tint.B, wave.Tint.A * fade);
        }
    }

    private void ClearBursts()
    {
        foreach (var mote in _motes)
        {
            if (mote.Node != null && GodotObject.IsInstanceValid(mote.Node))
                mote.Node.QueueFree();
        }

        _motes.Clear();
        foreach (var wave in _waves)
        {
            if (wave.Node != null && GodotObject.IsInstanceValid(wave.Node))
                wave.Node.QueueFree();
        }

        _waves.Clear();
    }

    private static Texture2D? LoadKeyZ()
    {
        if (ResourceLoader.Exists(KeyZPath))
        {
            var imported = GD.Load<Texture2D>(KeyZPath);
            if (imported != null && imported.GetWidth() > 0)
                return imported;
        }

        using var stream = typeof(DanmakuZKeyPrompt).Assembly.GetManifestResourceStream("BBT_STR/images/ui/KeyZ.png");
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

    private static Texture2D DiscTex()
    {
        if (_disc != null && GodotObject.IsInstanceValid(_disc))
            return _disc;

        const int size = 32;
        var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        var center = (size - 1) * 0.5f;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var d = new Vector2(x - center, y - center).Length() / center;
                var a = Mathf.Clamp(1f - d, 0f, 1f);
                image.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        }

        _disc = ImageTexture.CreateFromImage(image);
        return _disc;
    }

    private static Texture2D RingTex()
    {
        if (_ringTex != null && GodotObject.IsInstanceValid(_ringTex))
            return _ringTex;

        const int size = 64;
        var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        var center = (size - 1) * 0.5f;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var d = new Vector2(x - center, y - center).Length() / center;
                var ring = Mathf.Clamp(1f - Mathf.Abs(d - 0.72f) / 0.12f, 0f, 1f);
                var halo = Mathf.Clamp(1f - Mathf.Abs(d - 0.72f) / 0.28f, 0f, 1f) * 0.35f;
                var a = Mathf.Clamp(Mathf.Max(ring * ring, halo), 0f, 1f);
                image.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }

        _ringTex = ImageTexture.CreateFromImage(image);
        return _ringTex;
    }

    private static CanvasItemMaterial AdditiveMat()
    {
        if (_additive != null && GodotObject.IsInstanceValid(_additive))
            return _additive;

        _additive = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        return _additive;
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
                if (y < t) {
                    COLOR = vec4(0.0);
                    return;
                }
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
                COLOR = tex * COLOR;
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

    private sealed class Mote
    {
        internal Sprite2D? Node;

        internal Vector2 Vel;

        internal float Life;

        internal float Max;

        internal float StartScale;

        internal float Spin;

        internal Color Tint;
    }

    private sealed class Wave
    {
        internal Sprite2D? Node;

        internal float Life;

        internal float Max;

        internal float StartScale;

        internal float EndScale;

        internal Color Tint;
    }
}
