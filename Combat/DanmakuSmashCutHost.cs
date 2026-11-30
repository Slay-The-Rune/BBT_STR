using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes;

namespace BBT_STR.Combat;

/// <summary>
/// 原版 Smash Cut：拷贝整屏，沿战斗框中线横切，上下半屏 <c>sin/cos * 24</c> 错位并左右回卷。
/// 判定物体不移动。
/// </summary>
internal sealed class DanmakuSmashCutHost
{
    /// <summary>DR 在 640 宽下 24px；按视口宽度等比。</summary>
    private const float SlidePxAt640 = 24f;

    private const float TimerRadiansPerSec = 0.025f * 30f;

    private const float StepRate = 30f;

    /// <summary>结束时振幅 smootherstep 衰减，避免突然往中线归位。</summary>
    internal const float FadeSmoothSeconds = 0.95f;

    private static readonly int[] CutShakeX = [10, -9, 8, -7, 6, -5, 4, -3, 2, -1, 0];

    private const string SliceShaderCode =
        """
        shader_type canvas_item;
        uniform sampler2D screen_texture : hint_screen_texture, filter_linear, repeat_disable;
        uniform float cut_uv_y : hint_range(0.0, 1.0) = 0.5;
        uniform float top_offset_uv = 0.0;
        uniform float bottom_offset_uv = 0.0;

        void fragment() {
        	vec2 uv = SCREEN_UV;
        	float off = uv.y < cut_uv_y ? top_offset_uv : bottom_offset_uv;
        	uv.x = fract(uv.x - off);
        	COLOR = texture(screen_texture, uv);
        }
        """;

    private readonly DanmakuArena _arena;

    private Control? _root;

    private BackBufferCopy? _copy;

    private ColorRect? _slice;

    private ColorRect? _whiteBar;

    private ShaderMaterial? _material;

    private AudioStreamPlayer? _rumble;

    private float _rumbleVolume;

    private bool _started;

    private bool _fading;

    private float _fadeFromIntensity;

    private float _fadeElapsed;

    private float _timer = Mathf.Pi * 0.5f;

    private float _intensity;

    private float _barV = 96f;

    private float _stepAccum;

    internal DanmakuSmashCutHost(DanmakuArena arena) => _arena = arena;

    internal void Cut()
    {
        if (_started)
            return;

        _started = true;
        _timer = Mathf.Pi * 0.5f;
        _intensity = 0f;
        _barV = 96f;
        _stepAccum = 0f;
        _fading = false;
        _fadeElapsed = 0f;
        _fadeFromIntensity = 0f;

        EnsureOverlay();
        DanmakuCombatSounds.PlaySmashBurst();
        if (_root != null)
        {
            _rumble = DanmakuCombatSounds.StartSmashRumble(_root);
            _rumbleVolume = _rumble?.VolumeLinear ?? 0f;
        }
        ApplyPose();
    }

    internal void FadeOut()
    {
        if (!_started || _fading)
            return;

        _fading = true;
        _fadeFromIntensity = Mathf.Max(_intensity, 0.001f);
        _fadeElapsed = 0f;
    }

    internal bool IsFadedOut => _fading && _intensity <= 0.01f;

    internal void Tick(float delta)
    {
        if (!_started || delta <= 0f)
            return;

        _timer += TimerRadiansPerSec * delta;
        _stepAccum += delta * StepRate;

        if (_fading)
        {
            _fadeElapsed += delta;
            var t = Mathf.Clamp(_fadeElapsed / FadeSmoothSeconds, 0f, 1f);
            var s = t * t * t * (t * (t * 6f - 15f) + 10f);
            _intensity = _fadeFromIntensity * (1f - s);
            if (_rumble != null && GodotObject.IsInstanceValid(_rumble))
            {
                _rumble.VolumeLinear = _rumbleVolume * (1f - s);
                if (t >= 1f)
                    StopRumble();
            }
        }
        else
        {
            _intensity += (1f - _intensity) * (1f - Mathf.Pow(0.5f, delta * StepRate));
        }

        _barV *= Mathf.Pow(0.5f, delta * StepRate);
        if (_barV < 0.1f)
            _barV = 0f;

        ApplyPose();
    }

    internal void Dispose()
    {
        StopRumble();

        if (_root != null && GodotObject.IsInstanceValid(_root))
            _root.QueueFree();

        _root = null;
        _copy = null;
        _slice = null;
        _whiteBar = null;
        _material = null;
        _started = false;
    }

    private void StopRumble()
    {
        if (_rumble != null && GodotObject.IsInstanceValid(_rumble))
        {
            _rumble.Stop();
            _rumble.QueueFree();
        }

        _rumble = null;
    }

    private void EnsureOverlay()
    {
        var parent = NGame.Instance as Control
                     ?? _arena.GetSoulTransitionParent();
        if (parent == null || !GodotObject.IsInstanceValid(parent))
            return;

        var viewport = parent.GetViewportRect().Size;
        if (viewport.X < 1f || viewport.Y < 1f)
            viewport = new Vector2(1920f, 1080f);

        _root = new Control
        {
            Name = "DanmakuSmashCutFx",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            TopLevel = true,
            ZAsRelative = false,
            ZIndex = 160,
            Position = Vector2.Zero,
            Size = viewport,
        };
        parent.AddChildSafely(_root);
        parent.MoveChildSafely(_root, parent.GetChildCount() - 1);

        _copy = new BackBufferCopy
        {
            Name = "SmashCutCopy",
            CopyMode = BackBufferCopy.CopyModeEnum.Viewport,
            Rect = new Rect2(Vector2.Zero, viewport),
        };
        _root.AddChildSafely(_copy);

        _material = new ShaderMaterial { Shader = new Shader { Code = SliceShaderCode } };
        _slice = new ColorRect
        {
            Name = "SmashCutSlice",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = Colors.White,
            Position = Vector2.Zero,
            Size = viewport,
            Material = _material,
        };
        _root.AddChildSafely(_slice);

        _whiteBar = new ColorRect
        {
            Name = "SmashCutBar",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = Colors.White,
            ZIndex = 2,
        };
        _root.AddChildSafely(_whiteBar);
    }

    private void ApplyPose()
    {
        if (_root == null || _material == null)
            return;

        var viewport = _root.Size;
        if (viewport.X < 1f)
            viewport = new Vector2(1920f, 1080f);

        var slidePx = SlidePxAt640 * (viewport.X / 640f);
        var frame = (int)Mathf.Floor(_stepAccum);
        var shake = frame >= 1 && frame <= CutShakeX.Length
            ? CutShakeX[frame - 1] * (viewport.X / 640f)
            : 0f;
        var topPx = shake + Mathf.Sin(_timer) * slidePx * _intensity;
        var botPx = shake + Mathf.Cos(_timer) * slidePx * _intensity;

        _material.SetShaderParameter("cut_uv_y", ComputeCutUvY(viewport));
        _material.SetShaderParameter("top_offset_uv", topPx / viewport.X);
        _material.SetShaderParameter("bottom_offset_uv", botPx / viewport.X);

        if (_whiteBar == null || !GodotObject.IsInstanceValid(_whiteBar))
            return;

        var barH = _barV * (viewport.Y / 480f);
        var cutY = ComputeCutUvY(viewport) * viewport.Y;
        _whiteBar.Visible = barH > 0.05f && _intensity > 0.01f;
        _whiteBar.Size = new Vector2(viewport.X, barH);
        _whiteBar.Position = new Vector2(0f, cutY - barH * 0.5f);
        _whiteBar.Modulate = Colors.White with { A = Mathf.Clamp(_intensity, 0f, 1f) };
    }

    private float ComputeCutUvY(Vector2 viewport)
    {
        if (!GodotObject.IsInstanceValid(_arena.Node))
            return 0.5f;

        var mid = _arena.Node.GetGlobalTransformWithCanvas() * (_arena.Node.Size * 0.5f);
        return Mathf.Clamp(mid.Y / viewport.Y, 0.08f, 0.92f);
    }
}
