using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using MegaCrit.Sts2.Core.Rooms;

namespace BBT_STR.Combat;

/// <summary>
/// 黄魂建筑师 CG 的红魂特写：收框、心形压暗、闪白、逆时针转到尖头朝右、闪耀。
/// 仪式兽教学跟在战斗框里的那颗魂上，不另做一颗。着色器与黄魂 CG 共用。
/// </summary>
internal sealed class DanmakuSoulCloseup
{
    internal const float CutoutDim = 0.62f;

    internal const float ShineRingSpread = 0.38f;

    internal const float TipRight = -Mathf.Pi / 2f;

    private const float FrameSeconds = 0.75f;

    private const float FlashSeconds = 10f / 30f;

    private const float HoldAfterFlashSeconds = 0.45f;

    private const float RotateSeconds = 10f / 30f;

    private const float HoldBeforeShineSeconds = 14f / 30f;

    private const float ShineSpeed = 52f;

    private const float ShineEnd = 42f;

    private static readonly List<DanmakuSoulCloseup> Live = [];

    private static CombatManager? _hookedCombat;

    private Node? _parent;

    private CanvasLayer? _layer;

    private ColorRect? _cutout;

    private ShaderMaterial? _cutoutMaterial;

    private Node2D? _host;

    private Sprite2D? _ringFast;

    private Sprite2D? _ringSlow;

    private Sprite2D? _flash;

    private Texture2D? _mask;

    private Texture2D? _shineTexture;

    private Color _shineTint = Colors.White;

    private float _visualSize = 40f;

    private float _spriteScale = 1f;

    private float _dim;

    private float _phaseTime;

    private int _phase;

    private bool _shineNotified;

    private bool _running;

    private bool _fading;

    private float _fade;

    private float _fadeDuration = 6f / 30f;

    private float _fadeAlpha = 1f;

    private bool _dimFading;

    private float _dimFade;

    private float _dimFadeDuration = 0.45f;

    private float _dimAlpha = 1f;

    private bool _freed;

    private DanmakuSoul? _soul;

    private bool _raisedSoul;

    internal bool Running => _running;

    /// <summary>压暗、收框、闪耀或淡出还没做完。</summary>
    internal bool NeedsTick => !_freed && (_running || _fading || _dimFading);

    internal bool ShineStarted => _shineNotified;

    internal bool Finished { get; private set; }

    internal bool FadeFinished => !_fading && _fadeAlpha <= 0.001f;

    /// <summary>特写不再套小战斗框。调用方用真正的弹幕框定位。</summary>
    internal Rect2 BoxGlobalRect => new();

    /// <summary>压暗层所在的画布，Z 键提示要画在它上面。</summary>
    internal Node? OverlayRoot =>
        _layer != null && GodotObject.IsInstanceValid(_layer) ? _layer : null;

    internal static void FreeAll()
    {
        foreach (var closeup in Live.ToArray())
            closeup.Free();
    }

    internal bool TryBegin(Node parent, DanmakuSoul soul, Texture2D heart, float visualSize, Texture2D shineTexture, Color shineTint)
    {
        _parent = parent;
        _soul = soul;
        _mask = heart;
        _shineTexture = shineTexture;
        _shineTint = shineTint;
        _visualSize = Mathf.Max(8f, visualSize);
        _spriteScale = _visualSize / Mathf.Max(heart.GetWidth(), 1f);
        _freed = false;
        _dimAlpha = 1f;
        _dimFading = false;

        _layer = new CanvasLayer
        {
            Name = "CeremonialCloseupLayer",
            Layer = OverlayLayer(),
            FollowViewportEnabled = false,
        };
        parent.AddChildSafely(_layer);

        _cutoutMaterial = new ShaderMaterial { Shader = CutoutShader };
        _cutoutMaterial.SetShaderParameter("soul_tex", heart);
        _cutoutMaterial.SetShaderParameter("dim", 0f);
        _cutout = new ColorRect
        {
            Name = "CeremonialCloseupCutout",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = Colors.White,
            Material = _cutoutMaterial,
        };
        _layer.AddChild(_cutout);

        _host = new Node2D
        {
            Name = "CeremonialCloseup",
            ZIndex = 10,
        };
        _layer.AddChild(_host);

        _ringSlow = HeartSprite(heart, 12);
        _ringFast = HeartSprite(heart, 13);
        _host.AddChild(_ringSlow);
        _host.AddChild(_ringFast);

        soul.SetDrawAboveWorldVfx(true);
        _raisedSoul = true;
        _running = true;
        _phase = 0;
        _phaseTime = 0f;
        if (!Live.Contains(this))
            Live.Add(this);
        HookCombat();
        DanmakuTutorialSounds.PlayNoise();
        FitOverlay();
        Follow();
        return true;
    }

    internal void Advance(float dt, Action? onShineStart, Action<float>? onRotate)
    {
        if (_freed || _soul == null)
            return;

        if (_dimFading)
        {
            _dimFade += dt;
            var dimU = Mathf.Clamp(_dimFade / Mathf.Max(0.001f, _dimFadeDuration), 0f, 1f);
            _dimAlpha = 1f - dimU;
            if (dimU >= 1f)
            {
                _dimFading = false;
                _dimAlpha = 0f;
                ReleaseCutout();
            }
        }

        if (_fading)
        {
            _fade += dt;
            var u = Mathf.Clamp(_fade / Mathf.Max(0.001f, _fadeDuration), 0f, 1f);
            _fadeAlpha = 1f - u;
            ApplyFade();
            if (u >= 1f)
            {
                _fading = false;
                HidePresentation();
            }
        }

        if (!_running)
        {
            Follow();
            return;
        }

        _phaseTime += dt;
        switch (_phase)
        {
            case 0:
                StepFrame();
                break;
            case 1:
                StepFlash();
                break;
            case 2:
                if (_phaseTime >= HoldAfterFlashSeconds)
                    Next(3);
                break;
            case 3:
                StepRotate(onRotate);
                break;
            case 4:
                if (_phaseTime >= HoldBeforeShineSeconds)
                    BeginShine(onShineStart);
                break;
            case 5:
                StepShine();
                break;
        }

        Follow();
    }

    internal void BeginFade(float seconds)
    {
        _fadeDuration = Mathf.Max(0.01f, seconds);
        _fade = 0f;
        _fading = true;
        _fadeAlpha = 1f;
        if (!_dimFading && _cutout != null)
            FadeDim(seconds);
    }

    /// <summary>变橙之后压暗退掉。战斗框那一层的黑幕不跟着灵魂一起留在场上。</summary>
    internal void FadeDim(float seconds)
    {
        if (_freed || _cutout == null || !GodotObject.IsInstanceValid(_cutout))
            return;

        if (_dimFading && _dimAlpha <= 0.05f)
            return;

        _dimFadeDuration = Mathf.Max(0.05f, seconds);
        _dimFade = 0f;
        _dimFading = true;
    }

    internal void SetMask(Texture2D texture, float visualSize)
    {
        _mask = texture;
        _visualSize = Mathf.Max(8f, visualSize);
        _spriteScale = _visualSize / Mathf.Max(texture.GetWidth(), 1f);
        _cutoutMaterial?.SetShaderParameter("soul_tex", texture);
    }

    internal void Free()
    {
        if (_freed)
            return;

        _freed = true;
        _running = false;
        _fading = false;
        _dimFading = false;
        _dimAlpha = 0f;
        Live.Remove(this);
        if (_raisedSoul && _soul != null && GodotObject.IsInstanceValid(_soul.Node))
            _soul.SetDrawAboveWorldVfx(false);

        _raisedSoul = false;
        ReleaseCutout();
        FreeNode(_flash);
        FreeNode(_host);
        FreeNode(_layer);
        _flash = null;
        _host = null;
        _layer = null;
        _ringFast = null;
        _ringSlow = null;
    }

    private void StepFrame()
    {
        var t = Mathf.Clamp(_phaseTime / FrameSeconds, 0f, 1f);
        var e = EaseOutCubic(t);
        SetDim(Mathf.Lerp(0f, CutoutDim, e));
        if (t >= 1f)
        {
            StartFlash();
            Next(1);
        }
    }

    private void StartFlash()
    {
        if (_host == null || _mask == null)
            return;

        _flash = new Sprite2D
        {
            Texture = _mask,
            Centered = true,
            Scale = Vector2.One * _spriteScale,
            ZIndex = 20,
            Material = new ShaderMaterial { Shader = WhiteFlashShader },
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        _host.AddChild(_flash);
    }

    private void StepFlash()
    {
        if (_flash != null && GodotObject.IsInstanceValid(_flash))
        {
            var alpha = 1f - Mathf.Clamp(_phaseTime / FlashSeconds, 0f, 1f);
            _flash.Modulate = Colors.White with { A = alpha };
        }

        if (_phaseTime >= FlashSeconds)
        {
            if (_flash != null && GodotObject.IsInstanceValid(_flash))
                _flash.QueueFree();
            _flash = null;
            Next(2);
        }
    }

    private void StepRotate(Action<float>? onRotate)
    {
        var t = Mathf.Clamp(_phaseTime / RotateSeconds, 0f, 1f);
        onRotate?.Invoke(Mathf.Lerp(0f, TipRight, EaseOutCubic(t)));
        if (t >= 1f)
            Next(4);
    }

    private void BeginShine(Action? onShineStart)
    {
        if (!_shineNotified)
        {
            _shineNotified = true;
            onShineStart?.Invoke();
            if (_shineTexture != null)
            {
                _ringFast!.Texture = _shineTexture;
                _ringSlow!.Texture = _shineTexture;
                SetMask(_shineTexture, _visualSize);
            }

            _ringFast!.Visible = true;
            _ringSlow!.Visible = true;
            _ringFast.Rotation = 0f;
            _ringSlow.Rotation = 0f;
            DanmakuCombatSounds.PlayGreatShine(0.8f);
            DanmakuCombatSounds.PlayGreatShine(1f);
            DanmakuTutorialSounds.PlayClosetImpact();
            NGame.Instance?.ScreenShake(ShakeStrength.Medium, ShakeDuration.Short);
        }

        Next(5);
    }

    private void StepShine()
    {
        var siner = Mathf.Min(ShineEnd, _phaseTime * ShineSpeed);
        ApplyShine(siner);
        if (siner >= ShineEnd)
        {
            if (_ringFast != null)
                _ringFast.Visible = false;
            if (_ringSlow != null)
                _ringSlow.Visible = false;
            _running = false;
            Finished = true;
        }
    }

    private void ApplyShine(float siner)
    {
        if (_ringFast == null || _ringSlow == null)
            return;

        var fast = _spriteScale * (1f + (siner / 4f - 1f) * ShineRingSpread);
        _ringFast.Scale = Vector2.One * fast;
        _ringFast.Modulate = _shineTint with { A = Mathf.Max(0f, 1.6f - siner / 16f) };

        var slow = _spriteScale * (1f + (siner / 8f - 1f) * ShineRingSpread);
        _ringSlow.Scale = Vector2.One * slow;
        _ringSlow.Modulate = _shineTint with { A = Mathf.Max(0f, 1.6f - siner / 24f) };
    }

    private void Next(int phase)
    {
        _phase = phase;
        _phaseTime = 0f;
        if (phase == 3)
            DanmakuTutorialSounds.PlayNoise();
    }

    private void Follow()
    {
        if (_host == null || !GodotObject.IsInstanceValid(_host))
            return;

        _host.GlobalPosition = FollowCenter();
        FitOverlay();
        SyncCutout();
    }

    private Vector2 FollowCenter() =>
        _soul != null && GodotObject.IsInstanceValid(_soul.Node)
            ? _soul.GetGlobalHitboxCenter()
            : Vector2.Zero;

    private void SyncCutout()
    {
        if (_cutoutMaterial == null || _cutout == null || !GodotObject.IsInstanceValid(_cutout))
            return;

        var rect = _cutout.GetGlobalRect();
        if (rect.Size.X < 1f || rect.Size.Y < 1f)
            return;

        var center = FollowCenter();
        _cutoutMaterial.SetShaderParameter("soul_center_uv", (center - rect.Position) / rect.Size);
        _cutoutMaterial.SetShaderParameter("soul_size_uv", new Vector2(_visualSize, _visualSize) / rect.Size);
        _cutoutMaterial.SetShaderParameter("dim", _dim * _fadeAlpha * _dimAlpha);
    }

    private void SetDim(float dim)
    {
        _dim = dim;
        SyncCutout();
    }

    private Sprite2D HeartSprite(Texture2D texture, int z) =>
        new()
        {
            Texture = texture,
            Centered = true,
            Scale = Vector2.One * _spriteScale,
            ZIndex = z,
            Visible = false,
            Modulate = _shineTint,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };

    private void ApplyFade()
    {
        var color = Colors.White with { A = _fadeAlpha };
        if (_host != null && GodotObject.IsInstanceValid(_host))
            _host.Modulate = color;
        SyncCutout();
    }

    private void HidePresentation()
    {
        if (_ringFast != null)
            _ringFast.Visible = false;
        if (_ringSlow != null)
            _ringSlow.Visible = false;
        ReleaseCutout();
    }

    private void ReleaseCutout()
    {
        if (_cutout != null && GodotObject.IsInstanceValid(_cutout))
        {
            _cutout.Visible = false;
            _cutout.QueueFree();
        }

        _cutout = null;
        _cutoutMaterial = null;
    }

    private void FitOverlay()
    {
        if (_cutout == null || !GodotObject.IsInstanceValid(_cutout))
            return;

        var viewport = _cutout.GetViewport();
        if (viewport == null)
            return;

        var visible = viewport.GetVisibleRect();
        var size = visible.Size;
        if (size.X < 2f || size.Y < 2f)
        {
            var window = viewport.GetWindow();
            if (window == null)
                return;

            var win = window.Size;
            size = new Vector2(win.X, win.Y);
        }

        _cutout.CustomMinimumSize = size;
        _cutout.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
        _cutout.OffsetLeft = 0f;
        _cutout.OffsetTop = 0f;
        _cutout.OffsetRight = 0f;
        _cutout.OffsetBottom = 0f;
        _cutout.Position = visible.Position;
        _cutout.Size = size;
    }

    private static int OverlayLayer()
    {
        var node = NCombatRoom.Instance?.Ui as Node;
        while (node != null)
        {
            if (node is CanvasLayer canvas)
                return Mathf.Clamp(canvas.Layer + 1, 1, 80);

            node = node.GetParent();
        }

        return 20;
    }

    private static void HookCombat()
    {
        var combat = CombatManager.Instance;
        if (combat == null || _hookedCombat == combat)
            return;

        if (_hookedCombat != null)
            _hookedCombat.CombatEnded -= OnCombatEnded;

        _hookedCombat = combat;
        combat.CombatEnded += OnCombatEnded;
    }

    private static void OnCombatEnded(CombatRoom _) => FreeAll();

    private static void FreeNode(Node? node)
    {
        if (node != null && GodotObject.IsInstanceValid(node))
            node.QueueFree();
    }

    private static float EaseOutCubic(float t) => 1f - Mathf.Pow(1f - Mathf.Clamp(t, 0f, 1f), 3f);

    internal static Shader CutoutShader { get; } = new()
    {
        Code =
            """
            shader_type canvas_item;
            uniform sampler2D soul_tex : filter_nearest, repeat_disable;
            uniform vec2 soul_center_uv = vec2(0.5);
            uniform vec2 soul_size_uv = vec2(0.05);
            uniform float dim = 0.0;
            void fragment() {
                vec2 suv = (UV - soul_center_uv) / soul_size_uv + vec2(0.5);
                float mask = 0.0;
                if (suv.x > 0.0 && suv.x < 1.0 && suv.y > 0.0 && suv.y < 1.0)
                    mask = texture(soul_tex, suv).a;
                float hole = smoothstep(0.08, 0.45, mask);
                COLOR = vec4(0.0, 0.0, 0.0, dim * (1.0 - hole));
            }
            """,
    };

    internal static Shader WhiteFlashShader { get; } = new()
    {
        Code =
            """
            shader_type canvas_item;
            void fragment() {
                float mask = texture(TEXTURE, UV).a;
                COLOR = vec4(1.0, 1.0, 1.0, mask * COLOR.a);
            }
            """,
    };
}
