using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// 第五章 Flowey 橙魂（<c>obj_orangeheart</c>，<c>chargetype = 1</c>）。
/// 上下定速，按住确认键蓄力，松开后把镜头额外速度当成向右的冲刺。
/// 逻辑按 30fps 步进；像素按 2 倍对齐现有 40×40 魂图。
/// </summary>
internal static class DanmakuOrangeSoulGameplay
{
    internal const float DrFps = 30f;

    internal const float DrFrame = 1f / DrFps;

    /// <summary>Deltarune 像素 → 弹幕框像素。魂图 20×20 放大成 40×40。</summary>
    internal const float PixelScale = 2f;

    private const float MovePxPerDrFrame = 8f;

    /// <summary>蓄力时移速乘 <c>0.833…</c>（5/6）。</summary>
    private const float ChargeMoveScale = 5f / 6f;

    private const float CamBase = -16f;

    private const float ChargeFull = 16f;

    /// <summary>受伤时若无敌长于 24 帧就收到 24 帧。本模组没有护甲 id 35。</summary>
    internal const float IFrameSeconds = 24f / DrFps;

    /// <summary>GameMaker <c>c_orange</c>（<c>#FF8000</c>）。白心乘这个颜色。</summary>
    private static readonly Color GmOrange = Color.Color8(255, 128, 0);

    private static readonly Color GmYellow = Color.Color8(255, 255, 0);

    /// <summary><c>merge_color(c_yellow, c_orange, 0.5)</c>。</summary>
    private static readonly Color ChargeBarColor = GmYellow.Lerp(GmOrange, 0.5f);

    private const int TrailCount = 10;

    private static float _logicAccum;

    private static int _chargeCon;

    private static float _chargeTimer;

    private static float _additional;

    private static int _dashState;

    private static float _dashTimer;

    private static int _heartCooldown;

    private static float _glowTimer;

    private static int _clock;

    private static float _imageIndex;

    private static int _lastFrame = -1;

    private static bool _session;

    private static bool _iframeCapped;

    private static bool _dashing;

    private static int _stopDashBuffer;

    private static bool _trailReady;

    /// <summary>
    /// 残影横坐标是相对魂的镜头偏移（Deltarune 里魂的屏幕 x 不动）。
    /// 纵坐标记父节点坐标，上下移动时残影留在旧高度。
    /// </summary>
    private struct TrailSample
    {
        internal float LocalX;

        internal float ParentY;
    }

    private static readonly TrailSample[] Trail = new TrailSample[TrailCount];

    private static ShaderMaterial? _dashFog;

    private static DanmakuSoul? _fxSoul;

    private static readonly TextureRect[] Ghosts = new TextureRect[TrailCount];

    private static readonly TextureRect[] Orbs = new TextureRect[4];

    private static Control? _chargeClip;

    private static TextureRect? _chargeBar;

    private static TextureRect? _pulse;

    private static TextureRect? _dashA;

    private static TextureRect? _dashB;

    private static TextureRect? _dashHeart;

    internal static bool IsActive =>
        DanmakuSoulColorOverride.TryGetActive(out var color) && color == DanmakuSoulColor.Orange;

    internal static void OnSoulTextureApplied(DanmakuSoul soul)
    {
        if (!GodotObject.IsInstanceValid(soul.Node))
            return;

        if (DanmakuSoulTexture.IsDeathRedPresentation || !IsActive)
        {
            var clearTint = DanmakuSoulTexture.IsDeathRedPresentation
                || soul.Node.GetNodeOrNull<TextureRect>("OrangeOutline") != null;
            RemoveOutline(soul);
            if (clearTint)
                soul.SetSpriteSelfModulate(Colors.White);
            return;
        }

        _session = true;
        EnsureIFrames();
        soul.SetSpriteSelfModulate(GmOrange);
        EnsureOutline(soul);
    }

    internal static void ClearVisualsForDeath(DanmakuSoul soul)
    {
        RemoveOutline(soul);
        if (_fxSoul == soul)
        {
            DanmakuOrangeSoulSounds.StopCharge();
            FreeFx();
        }

        if (GodotObject.IsInstanceValid(soul.Node))
            soul.SetSpriteSelfModulate(Colors.White);
    }

    /// <summary>冲刺判定还没结束（含结束后 <c>stopdashbuffer</c> 的 4 帧）。墙类伤害以后可以读它。</summary>
    internal static bool IsDashing => _dashing;

    /// <summary>阶段结束调用。飞出动画仍留着橙心和描边，下次绑魂时再换回去。</summary>
    internal static void Reset()
    {
        var was = _session;
        if (_iframeCapped)
            DanmakuInvulnerability.ResetHitDuration();

        DanmakuOrangeSoulSounds.StopCharge();
        FreeFx();
        ClearState();
        if (!was)
            return;

        DanmakuGraze.SetLyingFlat(false);
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        foreach (var soul in arena.Souls)
        {
            if (GodotObject.IsInstanceValid(soul.Node))
                soul.GrazeAppear.SetLyingFlat(false);
        }
    }

    internal static void Tick(DanmakuSoul soul, double delta)
    {
        if (!IsActive || !soul.ParticipatesInDanmaku || !soul.IsBoundToLocalPlayer())
            return;

        if (!GodotObject.IsInstanceValid(soul.Node))
            return;

        if (DanmakuSoulTexture.IsDeathRedPresentation)
            return;

        _session = true;
        EnsureIFrames();
        soul.GrazeAppear.SetLyingFlat(true);
        DanmakuGraze.SetLyingFlat(true);
        soul.SetSpriteSelfModulate(GmOrange);
        EnsureOutline(soul);
        EnsureFx(soul);

        var dt = (float)delta;
        _logicAccum += dt;
        var guard = 0;
        while (_logicAccum >= DrFrame && guard++ < 5)
        {
            _logicAccum -= DrFrame;
            StepLogic(soul);
        }

        ApplyMovement(soul, dt);
        if (_chargeCon == 1)
            DanmakuOrangeSoulSounds.TickCharge(dt, ChargePitch());
        else
            DanmakuOrangeSoulSounds.StopCharge();

        UpdateHeartFrame(soul);
        UpdateFx(soul);
    }

    private static void EnsureIFrames()
    {
        if (DanmakuInvulnerability.ActiveHitDuration <= IFrameSeconds)
            return;

        DanmakuInvulnerability.ActiveHitDuration = IFrameSeconds;
        _iframeCapped = true;
    }

    private static void StepLogic(DanmakuSoul soul)
    {
        _clock++;
        if (_heartCooldown > 0)
            _heartCooldown--;

        var held = DanmakuInput.IsShootHeld();
        if (_chargeCon == 0 && _heartCooldown <= 0 && held)
        {
            _chargeCon = 1;
            _chargeTimer = 0f;
            _glowTimer = 0f;
        }

        if (_chargeCon == 1)
        {
            if (held)
            {
                _dashState = 1;
                _chargeTimer = Mathf.Min(ChargeFull, _chargeTimer + 1f);
                _additional = Mathf.Min(_chargeTimer, 8f) * 0.5f;
            }
            else
            {
                if (_chargeTimer < ChargeFull)
                    _chargeTimer = 8f + _chargeTimer * 0.5f;

                DanmakuOrangeSoulSounds.StopCharge();
                DanmakuOrangeSoulSounds.PlayExplosion();
                _chargeCon = 2;
                _dashTimer = 0f;
            }
        }

        if (_chargeCon == 2)
        {
            _dashState = 2;
            _dashing = true;
            _additional = -(2f + _chargeTimer);
            _chargeCon = 3;
        }

        if (_chargeCon == 3)
        {
            var dashTarg = 4f + _chargeTimer;
            _dashTimer += 1f;
            var t = dashTarg <= 0.001f ? 1f : _dashTimer / dashTarg;
            // scr_ease_out(..., 0) 原样返回 t，等于线性 lerp。
            _additional = Mathf.Lerp(_additional, 0f, t);
            if (_additional >= -1f)
            {
                _heartCooldown = 2;
                _chargeTimer = 0f;
                _dashState = 0;
                _additional = 0f;
                _chargeCon = 0;
                _dashTimer = 0f;
                _stopDashBuffer = 4;
            }
        }

        // 冲刺本体结束当下也会走进来，把 buffer 从 4 减到 3。
        if (_dashState == 0 || _chargeCon == 0 || _chargeCon == 1)
        {
            _stopDashBuffer--;
            if (_stopDashBuffer <= 0)
                _dashing = false;
        }

        if (_dashState == 1 && _chargeTimer >= ChargeFull)
            _glowTimer += 0.5f;

        if (IsSoulInvulnerable(soul))
        {
            _imageIndex += 0.25f;
            if (_imageIndex >= 2f)
                _imageIndex -= 2f;
        }
        else
        {
            _imageIndex = 0f;
        }

        StepTrail(soul);
    }

    private static float ChargePitch() =>
        Mathf.Min(0.5f + _chargeTimer * 0.05f, 1f);

    private static float CamSpeedDr() =>
        Mathf.Min(CamBase * 0.25f + _additional * 2f, 0f);

    private static void ApplyMovement(DanmakuSoul soul, float dt)
    {
        var dir = DanmakuInput.ReadMoveDirection();
        var speed = MovePxPerDrFrame * PixelScale * DrFps;
        if (_chargeCon == 1)
            speed *= ChargeMoveScale;

        var pos = soul.Node.Position;
        if (dir.Y != 0f)
            pos.Y += Mathf.Sign(dir.Y) * speed * dt;

        // 额外镜头速度为负：世界更快往左，等于魂往右冲。基础 -16 的巡航不推魂。
        if (_additional < 0f)
            pos.X += -_additional * PixelScale * DrFps * dt;

        soul.Node.Position = pos;
        Clamp(soul);
    }

    private static void Clamp(DanmakuSoul soul)
    {
        var heart = soul.GetPlayableClampBoundsInNode();
        var allowed = soul.GetAllowedNodePositionRectFor(heart);
        var pos = soul.Node.Position;
        var minY = allowed.Position.Y + 5f * PixelScale;
        var maxY = allowed.End.Y - 3f * PixelScale;
        if (maxY >= minY)
            pos.Y = Mathf.Clamp(pos.Y, minY, maxY);

        if (allowed.Size.X > 1f)
            pos.X = Mathf.Clamp(pos.X, allowed.Position.X, allowed.End.X);

        if (allowed.Size.Y > 1f && maxY < minY)
            pos.Y = Mathf.Clamp(pos.Y, allowed.Position.Y, allowed.End.Y);

        soul.Node.Position = pos;
        soul.ClampIntoPlayable();
    }

    private static bool IsSoulInvulnerable(DanmakuSoul soul) =>
        soul.BoundPlayerNetId is ulong netId
        && DanmakuInvulnerability.IsInvulnerable(netId, Time.GetTicksMsec());

    private static void UpdateHeartFrame(DanmakuSoul soul)
    {
        var frame = _imageIndex >= 1f ? 1 : 0;
        if (frame == _lastFrame)
            return;

        var texture = DanmakuOrangeSoulAssets.HeartFrame(frame);
        if (texture == null)
            return;

        soul.ApplyExternalSoulTexture(texture);
        soul.SetSpriteSelfModulate(GmOrange);
        _lastFrame = frame;
        var ghostTex = texture;
        for (var i = 0; i < Ghosts.Length; i++)
        {
            if (Ghosts[i] != null && GodotObject.IsInstanceValid(Ghosts[i]))
                Ghosts[i].Texture = ghostTex;
        }
    }

    private static void StepTrail(DanmakuSoul soul)
    {
        var camX = CamSpeedDr() * PixelScale;
        var parentY = HeartTopLeftParent(soul).Y;
        if (!_trailReady)
        {
            for (var i = 0; i < Trail.Length; i++)
                Trail[i] = new TrailSample { ParentY = parentY };

            _trailReady = true;
        }

        for (var a = Trail.Length - 1; a > 0; a--)
        {
            Trail[a].LocalX = Trail[a - 1].LocalX + camX;
            // ParentY 保持出生时的高度。
        }

        Trail[0].LocalX = camX;
        Trail[0].ParentY = parentY;
    }

    private static void UpdateFx(DanmakuSoul soul)
    {
        UpdateTrailVisual(soul);
        UpdateOrbs();
        UpdateChargeBar();
        UpdatePulse();
        UpdateDash();
    }

    private static void UpdateTrailVisual(DanmakuSoul soul)
    {
        var heart = DanmakuOrangeSoulAssets.HeartFrame(_lastFrame >= 1 ? 1 : 0);
        var camDr = CamSpeedDr();
        for (var a = 0; a < Ghosts.Length; a++)
        {
            var ghost = Ghosts[a];
            if (ghost == null || !GodotObject.IsInstanceValid(ghost))
                continue;

            if (!_trailReady)
            {
                ghost.Visible = false;
                continue;
            }

            if (a > 0 && Mathf.Abs(camDr) < 1f)
            {
                ghost.Visible = false;
                continue;
            }

            if (heart != null)
            {
                ghost.Texture = heart;
                ghost.Size = heart.GetSize();
            }

            var heartLocal = HeartLocal(ghost.Size);
            ghost.Position = new Vector2(heartLocal.X + Trail[a].LocalX, Trail[a].ParentY - soul.Node.Position.Y);
            var alpha = 0.55f - a * 0.05f;
            ghost.Modulate = new Color(GmOrange.R, GmOrange.G, GmOrange.B, alpha);
            ghost.Visible = alpha > 0.01f;
        }
    }

    private static void UpdateOrbs()
    {
        var show = _dashState == 1 && _chargeTimer > 0f && _chargeTimer < ChargeFull;
        var chargeTex = DanmakuOrangeSoulAssets.ChargeOrb;
        if (!show || chargeTex == null)
        {
            HideOrbs();
            return;
        }

        var zCharge = (_chargeTimer * 2f) % 35f;
        var gmScale = 4f - zCharge * 2f / 35f;
        var display = gmScale / 4f * PixelScale;
        var alf = _chargeTimer / 10f - 0.2f;
        var alpha = Mathf.Clamp(0.25f + alf * 0.75f, 0f, 1f);
        var texSize = chargeTex.GetSize();
        var pivot = texSize * (3f / 7f);
        var heart = HeartLocal(HeartTextureSize());

        for (var i = 0; i < Orbs.Length; i++)
        {
            var orb = Orbs[i];
            if (orb == null || !GodotObject.IsInstanceValid(orb))
                continue;

            var rot = i * 90f + zCharge * 5f;
            var rad = Mathf.DegToRad(rot);
            var radius = (35f - zCharge) * PixelScale;
            var offset = new Vector2(Mathf.Sin(rad), Mathf.Cos(rad)) * radius;
            var draw = heart + new Vector2(9f, 10f) * PixelScale - offset;
            orb.Texture = chargeTex;
            orb.Size = texSize;
            orb.PivotOffset = pivot;
            orb.Scale = Vector2.One * display;
            orb.Position = draw - pivot;
            orb.Modulate = new Color(1f, 1f, 1f, alpha);
            orb.Visible = true;
        }
    }

    private static void HideOrbs()
    {
        for (var i = 0; i < Orbs.Length; i++)
        {
            if (Orbs[i] != null && GodotObject.IsInstanceValid(Orbs[i]))
                Orbs[i].Visible = false;
        }
    }

    private static void UpdateChargeBar()
    {
        if (_chargeClip == null || _chargeBar == null
            || !GodotObject.IsInstanceValid(_chargeClip)
            || !GodotObject.IsInstanceValid(_chargeBar))
            return;

        var outline = DanmakuOrangeSoulAssets.OutlineFrame(1);
        if (outline == null || Mathf.Abs(_additional) < 0.001f)
        {
            _chargeClip.Visible = false;
            return;
        }

        float widthDr;
        if (_additional < 0f)
            widthDr = Mathf.Min(20f, Mathf.Abs(_additional * 1.11f));
        else
            widthDr = Mathf.Min(20f, Mathf.Abs(_chargeTimer * 1.25f));

        var size = outline.GetSize();
        var frac = Mathf.Clamp(widthDr / 20f, 0f, 1f);
        _chargeBar.Texture = outline;
        _chargeBar.Size = size;
        _chargeBar.Position = Vector2.Zero;
        _chargeBar.Modulate = ChargeBarColor;
        _chargeClip.Position = HeartLocal(size);
        _chargeClip.Size = new Vector2(size.X * frac, size.Y);
        _chargeClip.Visible = frac > 0.01f;
    }

    private static void UpdatePulse()
    {
        if (_pulse == null || !GodotObject.IsInstanceValid(_pulse))
            return;

        var show = _dashState == 1 && _chargeTimer >= ChargeFull;
        var outline = DanmakuOrangeSoulAssets.OutlineFrame(1);
        if (!show || outline == null)
        {
            _pulse.Visible = false;
            return;
        }

        var alpha = 0.5f + Mathf.Sin(_glowTimer) * 0.5f;
        var size = outline.GetSize();
        _pulse.Texture = outline;
        _pulse.Size = size;
        _pulse.Scale = Vector2.One;
        _pulse.Position = HeartLocal(size);
        _pulse.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(alpha, 0f, 1f));
        _pulse.Visible = true;
    }

    private static void UpdateDash()
    {
        var show = _dashState == 2;
        var dashTex = DanmakuOrangeSoulAssets.DashFrame(PositiveMod(_clock, 3));
        var heart = DanmakuOrangeSoulAssets.HeartFrame(0);
        if (!show || dashTex == null)
        {
            HideDash();
            return;
        }

        var wave = Mathf.Sin(_clock * 1.5f);
        var scaleA = 1.25f - (0.45f + wave * 0.2f);
        var scaleB = 1.25f - (0.225f + wave * 0.1f);
        var alphaA = 0.45f + wave * 0.2f;
        var alphaB = 0.225f + wave * 0.1f;
        PlaceDash(_dashA, dashTex, scaleA, new Color(GmOrange.R, GmOrange.G, GmOrange.B, Mathf.Clamp(alphaA, 0f, 1f)), fog: false);
        PlaceDash(_dashB, dashTex, scaleB, new Color(1f, 1f, 1f, Mathf.Clamp(alphaB, 0f, 1f)), fog: true);

        if (_dashHeart != null && heart != null && GodotObject.IsInstanceValid(_dashHeart))
        {
            var size = heart.GetSize();
            _dashHeart.Texture = heart;
            _dashHeart.Size = size;
            _dashHeart.Scale = Vector2.One;
            _dashHeart.Position = HeartLocal(size);
            _dashHeart.Modulate = new Color(GmYellow.R, GmYellow.G, GmYellow.B, Mathf.Clamp(alphaA, 0f, 1f));
            _dashHeart.Visible = true;
        }
    }

    private static void PlaceDash(TextureRect? dash, Texture2D tex, float scaleX, Color modulate, bool fog)
    {
        if (dash == null || !GodotObject.IsInstanceValid(dash))
            return;

        var size = tex.GetSize();
        var origin = new Vector2(39f * PixelScale, 3f * PixelScale);
        dash.Texture = tex;
        dash.Size = size;
        dash.PivotOffset = origin;
        dash.Scale = new Vector2(scaleX, 1f);
        dash.Position = HeartLocal(HeartTextureSize()) + new Vector2(-2f * PixelScale, 0f) - origin;
        // gpu_set_fog 把第二层残光换成纯黄，只留贴图 alpha。
        dash.Material = fog ? DashFogMaterial() : null;
        dash.Modulate = modulate;
        dash.Visible = true;
    }

    private static ShaderMaterial DashFogMaterial()
    {
        if (_dashFog != null && GodotObject.IsInstanceValid(_dashFog))
            return _dashFog;

        var shader = new Shader
        {
            Code =
                "shader_type canvas_item;\n" +
                "void fragment() {\n" +
                "    vec4 tex = texture(TEXTURE, UV);\n" +
                "    COLOR = vec4(1.0, 1.0, 0.0, tex.a);\n" +
                "}\n",
        };
        _dashFog = new ShaderMaterial { Shader = shader };
        return _dashFog;
    }

    private static void HideDash()
    {
        if (_dashA != null && GodotObject.IsInstanceValid(_dashA))
            _dashA.Visible = false;
        if (_dashB != null && GodotObject.IsInstanceValid(_dashB))
            _dashB.Visible = false;
        if (_dashHeart != null && GodotObject.IsInstanceValid(_dashHeart))
            _dashHeart.Visible = false;
    }

    private static Vector2 HeartTextureSize()
    {
        var heart = DanmakuOrangeSoulAssets.HeartFrame(0);
        return heart?.GetSize() ?? new Vector2(40f, 40f);
    }

    private static Vector2 HeartLocal(Vector2 textureSize) =>
        DanmakuSoul.HitboxSize * 0.5f - textureSize * 0.5f;

    private static Vector2 HeartTopLeftParent(DanmakuSoul soul) =>
        soul.Node.Position + HeartLocal(HeartTextureSize());

    private static int PositiveMod(int value, int modulo)
    {
        var m = value % modulo;
        return m < 0 ? m + modulo : m;
    }

    private static void EnsureOutline(DanmakuSoul soul)
    {
        var outlineTex = DanmakuOrangeSoulAssets.OutlineFrame(0);
        if (outlineTex == null || !GodotObject.IsInstanceValid(soul.Node))
            return;

        var outline = soul.Node.GetNodeOrNull<TextureRect>("OrangeOutline");
        if (outline == null)
        {
            outline = new TextureRect
            {
                Name = "OrangeOutline",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Keep,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                ZIndex = -2,
            };
            soul.Node.AddChildSafely(outline);
        }

        var size = outlineTex.GetSize();
        outline.Texture = outlineTex;
        outline.Size = size;
        outline.Position = HeartLocal(size);
        outline.Visible = true;
    }

    private static void RemoveOutline(DanmakuSoul soul)
    {
        if (!GodotObject.IsInstanceValid(soul.Node))
            return;

        var outline = soul.Node.GetNodeOrNull<TextureRect>("OrangeOutline");
        if (outline != null && GodotObject.IsInstanceValid(outline))
            outline.QueueFree();
    }

    private static void EnsureFx(DanmakuSoul soul)
    {
        if (_fxSoul == soul && Ghosts[0] != null && GodotObject.IsInstanceValid(Ghosts[0]))
            return;

        FreeFx();
        _fxSoul = soul;
        var heart = DanmakuOrangeSoulAssets.HeartFrame(0);
        for (var i = 0; i < Ghosts.Length; i++)
        {
            var ghost = MakeSprite($"OrangeGhost{i}", -4);
            if (heart != null)
            {
                ghost.Texture = heart;
                ghost.Size = heart.GetSize();
            }

            ghost.Visible = false;
            soul.Node.AddChildSafely(ghost);
            Ghosts[i] = ghost;
        }

        var chargeTex = DanmakuOrangeSoulAssets.ChargeOrb;
        for (var i = 0; i < Orbs.Length; i++)
        {
            var orb = MakeSprite($"OrangeChargeOrb{i}", -3);
            orb.Texture = chargeTex;
            if (chargeTex != null)
                orb.Size = chargeTex.GetSize();
            orb.Visible = false;
            soul.Node.AddChildSafely(orb);
            Orbs[i] = orb;
        }

        var clip = new Control
        {
            Name = "OrangeChargeClip",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ClipContents = true,
            ZIndex = -1,
            Visible = false,
        };
        var bar = MakeSprite("OrangeChargeBar", 0);
        clip.AddChildSafely(bar);
        soul.Node.AddChildSafely(clip);
        _chargeClip = clip;
        _chargeBar = bar;

        _pulse = MakeSprite("OrangeChargePulse", 1);
        _pulse.Visible = false;
        soul.Node.AddChildSafely(_pulse);

        _dashA = MakeSprite("OrangeDashA", 1);
        _dashB = MakeSprite("OrangeDashB", 1);
        _dashHeart = MakeSprite("OrangeDashHeart", 2);
        _dashA.Visible = false;
        _dashB.Visible = false;
        _dashHeart.Visible = false;
        soul.Node.AddChildSafely(_dashA);
        soul.Node.AddChildSafely(_dashB);
        soul.Node.AddChildSafely(_dashHeart);
    }

    private static TextureRect MakeSprite(string name, int z) =>
        new()
        {
            Name = name,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Keep,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            ZIndex = z,
        };

    private static void FreeFx()
    {
        FreeNode(Ghosts);
        FreeNode(Orbs);
        FreeOne(_chargeClip);
        FreeOne(_pulse);
        FreeOne(_dashA);
        FreeOne(_dashB);
        FreeOne(_dashHeart);
        _chargeClip = null;
        _chargeBar = null;
        _pulse = null;
        _dashA = null;
        _dashB = null;
        _dashHeart = null;
        _fxSoul = null;
        Array.Clear(Ghosts);
        Array.Clear(Orbs);
    }

    private static void FreeNode(TextureRect[] nodes)
    {
        for (var i = 0; i < nodes.Length; i++)
            FreeOne(nodes[i]);
    }

    private static void FreeOne(CanvasItem? node)
    {
        if (node != null && GodotObject.IsInstanceValid(node))
            node.QueueFree();
    }

    private static void ClearState()
    {
        _logicAccum = 0f;
        _chargeCon = 0;
        _chargeTimer = 0f;
        _additional = 0f;
        _dashState = 0;
        _dashTimer = 0f;
        _heartCooldown = 0;
        _dashing = false;
        _stopDashBuffer = 0;
        _glowTimer = 0f;
        _clock = 0;
        _imageIndex = 0f;
        _lastFrame = -1;
        _session = false;
        _iframeCapped = false;
        _trailReady = false;
        Array.Clear(Trail);
    }
}
