using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Combat;

/// <summary>
/// Deltarune 第五章 <c>obj_orangeheart</c>（<c>chargetype = 1</c>，推镜头）。
/// 原魂节点仍是受击 / 擦弹判定，每逻辑帧把位置写回去；画面用原作精灵另画。
/// 逻辑按 30fps 整帧推进，位移和镜头速度乘 <see cref="DanmakuOrangeSoulAssets.PixelScale"/>。
/// 判定仍落在逻辑帧上；心、残影和灰杆的画面位置在两帧之间补间。
/// </summary>
internal static class DanmakuOrangeSoulGameplay
{
    internal const float LogicFps = 30f;

    internal const float MoveSpeedDr = 8f;

    internal const float ChargeMoveScale = 0.8333333333333334f;

    internal const float ChargeFull = 16f;

    internal const float CameraBaseDr = -16f;

    /// <summary>无敌帧上限 24 个逻辑帧。没有护甲 id 35，不走 29 那一档。</summary>
    internal const float InvulnCapSeconds = 24f / LogicFps;

    private const float StepSeconds = 1f / LogicFps;

    private const int TrailCount = 10;

    /// <summary>原作出生点是框中心再往左 75。640 宽画面上大约在 38% 处，宽框按这个比例锁。</summary>
    private const float ReferenceCameraWidthDr = 640f;

    private const float SpawnLeftOfCenterDr = 75f;

    private static readonly Vector2 HeartTopLeft =
        DanmakuSoul.HitboxSize * 0.5f
        - Vector2.One * (DanmakuOrangeSoulAssets.HeartSourceSize * DanmakuOrangeSoulAssets.PixelScale * 0.5f);

    private static readonly Vector2 HeartDrawSize =
        Vector2.One * (DanmakuOrangeSoulAssets.HeartSourceSize * DanmakuOrangeSoulAssets.PixelScale);

    private static bool _ready;

    private static float _accum;

    private static float _nodeY;

    private static float _fromY;

    private static float _toY;

    private static int _chargeCon;

    private static float _chargeTimer;

    private static int _dashState;

    private static bool _dashing;

    /// <summary>本渲染帧的蓄力键。逻辑步里不再各读一次，避免一帧内松紧不一致。</summary>
    private static bool _shootDown;

    /// <summary>连续多少个渲染帧没按住蓄力键。按住时冲刺残光不许出现。</summary>
    private static int _shootUpFrames;

    private static float _heartCooldown;

    private static float _dashTimer;

    private static float _stopDashBuffer;

    private static int _chargeType = 1;

    private static bool _scrolling = true;

    private static float _doLines = 0.25f;

    private static float _base = CameraBaseDr;

    private static float _baseOriginal = CameraBaseDr;

    private static float _additional;

    private static float _fakeCamX;

    private static float _fakeCamSpeed;

    private static bool _canCharge = true;

    private static bool _canMoveVertically = true;

    private static bool _drawAfterimages = true;

    private static bool _rotateControl;

    private static int _shakeHeart;

    private static float _glowTimer;

    private static float _imageIndex;

    private static int _time;

    private static float _height;

    private static float _heightVal = -Mathf.Pi;

    private static float _heightFrames = 37f;

    // 教学 type 637 才会改这两项。默认一直在滚，标记帧用不上；框高已经按橙魂固定，缩放保持 1。
#pragma warning disable CS0414
    private static int _bgFrame;

    private static float _scaleFactor = 1f;
#pragma warning restore CS0414

    private static bool _lockX = true;

    private static float _nodeX;

    private static float _imageAngle;

    private static readonly Vector2[] _prev = new Vector2[TrailCount];

    private static readonly Vector2[] _prevFrom = new Vector2[TrailCount];

    private static Control? _fxRoot;

    private static TextureRect? _outline;

    private static TextureRect? _heart;

    private static TextureRect? _slot;

    private static TextureRect? _pulse;

    private static TextureRect? _shadow;

    private static TextureRect? _dash;

    private static TextureRect? _dashFog;

    private static TextureRect? _heartFog;

    private static readonly TextureRect[] Orbs = new TextureRect[4];

    private static readonly TextureRect[] Trails = new TextureRect[TrailCount];

    private static AtlasTexture? _slotAtlas;

    private static ShaderMaterial? _fog;

    private static readonly List<Burst> Bursts = new();

    private static readonly RandomNumberGenerator Rng = new();

    internal static bool IsActive =>
        DanmakuSoulColorOverride.TryGetActive(out var color) && color == DanmakuSoulColor.Orange;

    internal static bool IsDashing => _dashing;

    /// <summary>蓄力比例，<c>chargetimer / 16</c>。Z 键圈用这个。</summary>
    internal static float Charge01 => Mathf.Clamp(_chargeTimer / ChargeFull, 0f, 1f);

    /// <summary>推镜头附加量。撞上时 <c>|值| &gt; 13</c> 算强撞。</summary>
    internal static float Additional => _additional;

    /// <summary>顿帧：逻辑步停住，画面留在这一帧。</summary>
    internal static bool Hitstop { get; set; }

    /// <summary>
    /// 教学第一次松开时仍播第二下爆炸，但不把滚屏打开。
    /// 框展开完再由 <see cref="ArmScroll"/> 接到 −16。
    /// </summary>
    internal static bool PreserveScrollHold { get; set; }

    internal static void EnterSquareTutorial(DanmakuSoul soul)
    {
        PreserveScrollHold = true;
        Hitstop = false;
        _scrolling = false;
        _doLines = 0f;
        _canCharge = true;
        _canMoveVertically = false;
        _drawAfterimages = false;
        _base = 0f;
        _baseOriginal = 0f;
        _additional = 0f;
        _fakeCamSpeed = 0f;
        _fakeCamX = 0f;
        _lockX = false;
        _chargeCon = 0;
        _chargeTimer = 0f;
        _dashState = 0;
        _dashing = false;
        _shootDown = false;
        _shootUpFrames = 0;
        _stopDashBuffer = 0f;
        _imageAngle = 0f;
        _shakeHeart = 0;
        _nodeX = soul.Node.Position.X;
        _nodeY = soul.Node.Position.Y;
        _fromY = _nodeY;
        _toY = _nodeY;
        DanmakuOrangeSoulScroll.SetPresentation(0f, 1f);
    }

    internal static void ArmScroll(float baseDr)
    {
        PreserveScrollHold = false;
        _scrolling = true;
        _baseOriginal = baseDr;
        _base = baseDr;
        _canMoveVertically = true;
        _drawAfterimages = true;
        _lockX = true;
        _doLines = 0.25f;
        _fakeCamX = 0f;
        _fakeCamSpeed = baseDr;
    }

    internal static void SetLogicPosition(DanmakuSoul soul, Vector2 nodePosition)
    {
        _nodeX = nodePosition.X;
        _nodeY = nodePosition.Y;
        _fromY = nodePosition.Y;
        _toY = nodePosition.Y;
        if (GodotObject.IsInstanceValid(soul.Node))
            soul.Node.Position = nodePosition;
    }

    internal static Vector2 GetLockedNodePosition(DanmakuSoul soul)
    {
        var bounds = soul.PlayableBounds;
        return new Vector2(
            HeartLeftIn(bounds) - HeartTopLeft.X,
            ClampNodeY(bounds, bounds.GetCenter().Y - HeartTopLeft.Y));
    }

    internal static void ClearDash()
    {
        _dashState = 0;
        _dashing = false;
        _shootDown = false;
        _shootUpFrames = 0;
        _chargeCon = 0;
        _chargeTimer = 0f;
        _additional = 0f;
        _dashTimer = 0f;
        _stopDashBuffer = 0f;
        DanmakuOrangeSoulSounds.StopChargeLoop();
    }

    internal static void SetHeartShake(int frames) => _shakeHeart = Math.Max(0, frames);

    internal static void SetImageAngleDegrees(float degrees) => _imageAngle = Mathf.DegToRad(degrees);

    internal static void Reset()
    {
        DanmakuOrangeSoulSounds.StopChargeLoop();
        ClearFx();
        DanmakuOrangeSoulScroll.Clear();
        _ready = false;
        _accum = 0f;
        _nodeY = 0f;
        _fromY = 0f;
        _toY = 0f;
        _chargeCon = 0;
        _chargeTimer = 0f;
        _dashState = 0;
        _dashing = false;
        _shootDown = false;
        _shootUpFrames = 0;
        _heartCooldown = 0f;
        _dashTimer = 0f;
        _stopDashBuffer = 0f;
        _chargeType = 1;
        _scrolling = true;
        _doLines = 0.25f;
        _base = CameraBaseDr;
        _baseOriginal = CameraBaseDr;
        _additional = 0f;
        _fakeCamX = 0f;
        _fakeCamSpeed = 0f;
        _canCharge = true;
        _canMoveVertically = true;
        _drawAfterimages = true;
        _rotateControl = false;
        _shakeHeart = 0;
        _glowTimer = 0f;
        _imageIndex = 0f;
        _time = 0;
        _height = 0f;
        _heightVal = -Mathf.Pi;
        _heightFrames = 37f;
        _bgFrame = 0;
        _scaleFactor = 1f;
        _lockX = true;
        _nodeX = 0f;
        _imageAngle = 0f;
        Hitstop = false;
        PreserveScrollHold = false;
        Array.Clear(_prev);
        Array.Clear(_prevFrom);
        DanmakuGraze.SetLyingFlat(false);
    }

    internal static void ClearVisualsForDeath()
    {
        DanmakuOrangeSoulSounds.StopChargeLoop();
        ClearFx();
        DanmakuOrangeSoulScroll.Clear();
        DanmakuGraze.SetLyingFlat(false);
    }

    internal static void Tick(DanmakuSoul soul, double delta)
    {
        if (!IsActive || !soul.ParticipatesInDanmaku || !soul.IsBoundToLocalPlayer())
            return;

        if (!GodotObject.IsInstanceValid(soul.Node))
            return;

        if (soul.ScriptedMotion || Hitstop)
        {
            _nodeX = soul.Node.Position.X;
            _nodeY = soul.Node.Position.Y;
            _fromY = _nodeY;
            _toY = _nodeY;
            if (_shakeHeart > 0)
                _shakeHeart--;
            if (_fxRoot != null && GodotObject.IsInstanceValid(_fxRoot))
                _fxRoot.Position = Vector2.Zero;
            if (!Hitstop)
                DanmakuOrangeSoulSounds.TickChargeLoop((float)delta);
            Present(soul, 1f);
            return;
        }

        Ensure(soul);
        soul.GrazeAppear.SetLyingFlat(true);
        DanmakuGraze.SetLyingFlat(true);

        _shootDown = DanmakuInput.IsShootHeld();
        if (_shootDown)
            _shootUpFrames = 0;
        else if (_shootUpFrames < 8)
            _shootUpFrames++;

        _accum += (float)delta;
        var steps = 0;
        while (_accum >= StepSeconds && steps < 4)
        {
            _accum -= StepSeconds;
            StepLogic(soul);
            steps++;
        }

        var fraction = Mathf.Clamp(_accum / StepSeconds, 0f, 1f);
        DanmakuOrangeSoulSounds.TickChargeLoop((float)delta);
        Present(soul, fraction);
    }

    private static void Ensure(DanmakuSoul soul)
    {
        if (_ready && _fxRoot != null && GodotObject.IsInstanceValid(_fxRoot) && _fxRoot.GetParent() == soul.Node)
            return;

        ClearFx();
        _nodeY = ClampNodeY(soul, soul.Node.Position.Y);
        _fromY = _nodeY;
        _toY = _nodeY;
        WritePosition(soul);
        var origin = VisualOrigin(soul);
        for (var i = 0; i < TrailCount; i++)
        {
            _prev[i] = origin;
            _prevFrom[i] = origin;
        }

        _fxRoot = new Control
        {
            Name = "OrangeHeartFx",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        soul.Node.AddChildSafely(_fxRoot);

        _shadow = MakeRect(_fxRoot, "Shadow", -4);
        for (var i = 0; i < TrailCount; i++)
            Trails[i] = MakeRect(_fxRoot, $"Trail{i}", -3);
        for (var i = 0; i < Orbs.Length; i++)
            Orbs[i] = MakeRect(_fxRoot, $"Charge{i}", -2);
        _outline = MakeRect(_fxRoot, "Outline", -1);
        _slot = MakeRect(_fxRoot, "ChargeSlot", -1);
        _heart = MakeRect(_fxRoot, "Heart", 0);
        _pulse = MakeRect(_fxRoot, "FullCharge", 1);
        _dash = MakeRect(_fxRoot, "Dash", 2);
        _dashFog = MakeRect(_fxRoot, "DashFog", 3);
        _heartFog = MakeRect(_fxRoot, "HeartFog", 4);
        _dashFog.Material = FogMaterial();
        _heartFog.Material = FogMaterial();
        _ready = true;
    }

    private static void StepLogic(DanmakuSoul soul)
    {
        _fromY = _nodeY;
        _time++;
        if (soul.BoundPlayerNetId is ulong netId)
            DanmakuInvulnerability.CapRemaining(netId, InvulnCapSeconds);

        var scale = DanmakuOrangeSoulAssets.PixelScale;
        var move = MoveSpeedDr * scale;
        if (_chargeCon == 1)
            move *= ChargeMoveScale;

        if (_canMoveVertically && !_rotateControl)
        {
            var input = DanmakuInput.ReadMoveDirection();
            if (input.Y < 0f)
                _nodeY -= move;
            if (input.Y > 0f)
                _nodeY += move;
        }

        if (_chargeCon != 4)
            _base = _baseOriginal;

        if (Mathf.IsEqualApprox(_doLines, 0.25f))
            _nodeY = ClampNodeY(soul, _nodeY);

        _toY = _nodeY;
        WritePosition(soul);
        _heartCooldown = Approach(_heartCooldown, 0f, 1f);

        // 按住 = dashstate 1（只有蓄力环）。松手要连续两帧都松开，避免按键抖一下就进入冲刺把残光画出来。
        if (_chargeCon == 0 && _shakeHeart <= 0 && _heartCooldown <= 0f && _canCharge && _shootDown)
        {
            _chargeCon = 1;
            DanmakuOrangeSoulSounds.BeginChargeLoop();
            _chargeTimer = 0f;
            _glowTimer = 0f;
        }

        if (_chargeCon == 1)
        {
            if (_shootDown || _shootUpFrames < 2)
            {
                _dashState = 1;
                if (_shootDown)
                {
                    _chargeTimer = Approach(_chargeTimer, ChargeFull, 1f);
                    DanmakuOrangeSoulSounds.SetChargeLoopPitch(_chargeTimer);
                    if (_scrolling)
                        _additional = Mathf.Min(_chargeTimer, 8f) * 0.5f;
                }
            }
            else
            {
                if (_chargeTimer < ChargeFull)
                    _chargeTimer = 8f + _chargeTimer * 0.5f;

                DanmakuOrangeSoulSounds.StopChargeLoop();
                DanmakuOrangeSoulSounds.PlayExplosionMmx3(0.5f, 2f);
                _chargeCon = 2;
                _dashTimer = 0f;
            }
        }

        if (_chargeType == 1 && _chargeCon == 2)
        {
            _dashState = 2;
            _dashing = true;
            if (!_scrolling)
            {
                DanmakuOrangeSoulSounds.PlayExplosionMmx3(1f, 1f);
                if (!PreserveScrollHold)
                {
                    _scrolling = true;
                    _baseOriginal = -11f;
                    _base = -11f;
                    _canMoveVertically = true;
                    _drawAfterimages = true;
                    _bgFrame = 1;
                }
            }

            _additional = -(2f + _chargeTimer);
            _chargeCon = 3;
        }

        if (_chargeType == 1 && _chargeCon == 3)
        {
            var dashTarget = 4f + _chargeTimer;
            _dashTimer += 1f;
            var t = dashTarget <= 0.0001f ? 1f : _dashTimer / dashTarget;
            // scr_ease_out(..., 0) 是线性。每帧对当前值再 lerp 一次，不是从起点匀速拉到 0。
            _additional = Mathf.Lerp(_additional, 0f, t);
            if (_additional >= -1f)
            {
                _heartCooldown = 2f;
                _chargeTimer = 0f;
                _dashState = 0;
                _additional = 0f;
                _chargeCon = 0;
                _dashTimer = 0f;
                _stopDashBuffer = 4f;
            }
        }

        if (_dashState == 0 || _chargeCon == 0 || _chargeCon == 1)
        {
            _stopDashBuffer -= 1f;
            if (_stopDashBuffer <= 0f)
                _dashing = false;
        }

        if (_chargeCon != 1)
            DanmakuOrangeSoulSounds.StopChargeLoop();

        StepHurtFrame(soul);
        StepCamera();
        StepTrail(soul);
        StepHeight(soul);
        StepBursts();
    }

    private static void StepHurtFrame(DanmakuSoul soul)
    {
        var inv = soul.BoundPlayerNetId is ulong netId
                  && DanmakuInvulnerability.IsInvulnerable(netId, Time.GetTicksMsec());
        if (!inv)
        {
            _imageIndex = 0f;
            return;
        }

        _imageIndex += 0.25f;
        if (_imageIndex >= 2f)
            _imageIndex -= 2f;
    }

    private static void StepCamera()
    {
        _fakeCamSpeed = _base + _additional;
        _fakeCamX += _fakeCamSpeed;
    }

    private static void StepTrail(DanmakuSoul soul)
    {
        if (!_drawAfterimages)
            return;

        Array.Copy(_prev, _prevFrom, TrailCount);
        var camDr = Mathf.Min(_base * 0.25f + _additional * 2f, 0f);
        var camPx = camDr * DanmakuOrangeSoulAssets.PixelScale;
        for (var a = TrailCount - 1; a > 0; a--)
            _prev[a] = _prev[a - 1] + new Vector2(camPx, 0f);

        _prev[0] = VisualOrigin(soul) + new Vector2(camPx, 0f);
    }

    private static void StepHeight(DanmakuSoul soul)
    {
        if (!Mathf.IsEqualApprox(_heightVal, -Mathf.Pi))
        {
            var step = Mathf.Pi / Mathf.Max(1f, _heightFrames);
            _heightVal = Approach(_heightVal, Mathf.Pi, step);
            if (_heightVal >= Mathf.Pi - 0.0001f)
                Land(soul);
        }

        _height = Mathf.Sin(_heightVal) * 105f;
        if (_shakeHeart > 0)
            _shakeHeart--;

        if (_dashState == 1 && _chargeTimer >= ChargeFull)
            _glowTimer += 0.5f;
    }

    private static void Land(DanmakuSoul soul)
    {
        _heightVal = -Mathf.Pi;
        _heightFrames += Mathf.Floor((37f - _heightFrames) * 0.5f);
        _additional = 0f;
        _chargeCon = 3;
        DanmakuOrangeSoulSounds.PlaySplash();
        SpawnLanding(soul);
    }

    private static void StepBursts()
    {
        var cam = _fakeCamSpeed * DanmakuOrangeSoulAssets.PixelScale;
        for (var i = Bursts.Count - 1; i >= 0; i--)
        {
            if (!Bursts[i].Tick(cam))
            {
                Bursts[i].Free();
                Bursts.RemoveAt(i);
            }
        }
    }

    private static void Present(DanmakuSoul soul, float fraction)
    {
        soul.SetBuiltinSpriteVisible(false);
        var parent = soul.Node.GetParent() as Control;
        if (parent != null)
        {
            // 刚走完一步时 fraction≈0，先画上一步的镜头，再滑向这一步。和心的 Y 同一套滞后。
            var visualCamDr = _fakeCamX - _fakeCamSpeed * (1f - fraction);
            DanmakuOrangeSoulScroll.Tick(parent, visualCamDr);
        }

        if (_fxRoot != null && GodotObject.IsInstanceValid(_fxRoot))
        {
            var visualY = Mathf.Lerp(_fromY, _toY, fraction);
            var shake = _shakeHeart > 0
                ? new Vector2(Rng.RandfRange(-2f, 2f), Rng.RandfRange(-2f, 2f))
                : Vector2.Zero;
            _fxRoot.PivotOffset = HeartTopLeft + HeartDrawSize * 0.5f;
            _fxRoot.Rotation = _imageAngle;
            _fxRoot.Position = new Vector2(0f, visualY - soul.Node.Position.Y) + shake;
        }

        if (_heart == null || !GodotObject.IsInstanceValid(_heart))
            return;

        var lift = new Vector2(0f, -_height * DanmakuOrangeSoulAssets.PixelScale);
        var ground = HeartTopLeft;
        var top = ground + lift;
        var frame = (int)_imageIndex;
        var heartTex = DanmakuOrangeSoulAssets.HeartWhite(frame) ?? DanmakuOrangeSoulAssets.HeartWhite(0);
        Show(_heart, heartTex, top, HeartDrawSize, DanmakuOrangeSoulAssets.GmOrange, heartTex != null);
        Show(_outline, DanmakuOrangeSoulAssets.Outline(0), top, HeartDrawSize, DanmakuOrangeSoulAssets.GmOrange, true);
        PresentSlot(top);
        PresentPulse(top);
        PresentOrbs(top);
        PresentDash(top);
        PresentShadow(ground);
        PresentTrails(soul, fraction);
    }

    private static void PresentSlot(Vector2 top)
    {
        if (_slot == null)
            return;

        float widthDr = 0f;
        if (_chargeCon != 5)
        {
            if (_additional < 0f)
                widthDr = Mathf.Min(20f, Mathf.Abs(_additional * 1.11f));
            else if (_additional > 0f)
                widthDr = Mathf.Min(20f, Mathf.Abs(_chargeTimer * 1.25f));
        }

        var texture = DanmakuOrangeSoulAssets.Outline(1);
        if (texture == null || widthDr < 0.5f)
        {
            _slot.Visible = false;
            return;
        }

        _slotAtlas ??= new AtlasTexture();
        _slotAtlas.Atlas = texture;
        _slotAtlas.Region = new Rect2(0f, 0f, widthDr, DanmakuOrangeSoulAssets.HeartSourceSize);
        _slot.Texture = _slotAtlas;
        _slot.Position = top;
        _slot.Size = new Vector2(HeartDrawSize.X * (widthDr / 20f), HeartDrawSize.Y);
        _slot.Scale = Vector2.One;
        _slot.Modulate = DanmakuOrangeSoulAssets.ChargeSlot;
        _slot.Visible = true;
    }

    private static void PresentPulse(Vector2 top)
    {
        if (_pulse == null)
            return;

        if (_dashState != 1 || _chargeTimer < ChargeFull)
        {
            _pulse.Visible = false;
            return;
        }

        var alpha = 0.5f + Mathf.Sin(_glowTimer) * 0.5f;
        Show(_pulse, DanmakuOrangeSoulAssets.Outline(1), top, HeartDrawSize, new Color(1f, 1f, 1f, alpha), true);
    }

    private static void PresentOrbs(Vector2 top)
    {
        var show = _dashState == 1 && _chargeTimer < ChargeFull;
        var texture = DanmakuOrangeSoulAssets.ChargeOrb;
        var zCharge = (_chargeTimer * 2f) % 35f;
        var alf = _chargeTimer / 10f - 0.2f;
        var alpha = 0.25f + alf * 0.75f;
        var gm = 4f - zCharge * 2f / 35f;
        var display = gm * DanmakuOrangeSoulAssets.PixelScale;
        var origin = new Vector2(3f, 3f);
        var radius = 35f - zCharge;
        for (var i = 0; i < Orbs.Length; i++)
        {
            var orb = Orbs[i];
            if (orb == null || !GodotObject.IsInstanceValid(orb))
                continue;

            if (!show || texture == null)
            {
                orb.Visible = false;
                continue;
            }

            var rot = i * 90f + zCharge * 5f;
            var rad = Mathf.DegToRad(rot);
            var xx = Mathf.Sin(rad) * radius;
            var yy = Mathf.Cos(rad) * radius;
            var center = top + new Vector2(9f - xx, 10f - yy) * DanmakuOrangeSoulAssets.PixelScale;
            orb.Texture = texture;
            orb.Size = texture.GetSize();
            orb.Scale = Vector2.One * display;
            orb.Position = center - origin * display;
            orb.Modulate = new Color(1f, 1f, 1f, alpha);
            orb.Visible = true;
        }
    }

    private static void PresentDash(Vector2 top)
    {
        if (_dash == null || _dashFog == null || _heartFog == null)
            return;

        // obj_orangeheart Draw：spr_orangeheart_dash 只在 dashstate == 2（松手后的冲刺）。
        // dashstate == 1 只画 spr_yheart_charge 四向环，蓄满再叠一层描边脉冲，不画这颗弹头。
        if (_dashState != 2 || _chargeCon != 3 || _shootDown)
        {
            _dash.Visible = false;
            _dashFog.Visible = false;
            _heartFog.Visible = false;
            return;
        }

        var wave = Mathf.Sin(_time * 1.5f);
        var texture = DanmakuOrangeSoulAssets.Dash(_time);
        var anchor = top + new Vector2(-2f, 0f) * DanmakuOrangeSoulAssets.PixelScale;
        var origin = new Vector2(39f, 3f);
        if (_chargeCon != 5 && texture != null)
        {
            var scaleX = 1.25f - (0.45f + wave * 0.2f);
            var alpha = 0.45f + wave * 0.2f;
            PlaceOrigin(_dash, texture, anchor, origin, new Vector2(scaleX, 1f), DanmakuOrangeSoulAssets.GmOrange with { A = alpha });

            var fogScale = 1.25f - (0.225f + wave * 0.1f);
            var fogAlpha = 0.225f + wave * 0.1f;
            PlaceOrigin(_dashFog, texture, anchor, origin, new Vector2(fogScale, 1f), new Color(1f, 1f, 1f, fogAlpha));
        }
        else
        {
            _dash.Visible = false;
            _dashFog.Visible = false;
        }

        var heart = DanmakuOrangeSoulAssets.HeartWhite(0);
        var heartAlpha = 0.45f + wave * 0.2f;
        Show(_heartFog, heart, top, HeartDrawSize, new Color(1f, 1f, 1f, heartAlpha), heart != null);
    }

    private static void PresentShadow(Vector2 ground)
    {
        if (_shadow == null)
            return;

        var texture = DanmakuOrangeSoulAssets.Shadow;
        if (_height <= 0f || texture == null)
        {
            _shadow.Visible = false;
            return;
        }

        var sine = Mathf.Sin(_heightVal);
        var gm = new Vector2(3f - sine, 1.5f - sine * 0.5f);
        var anchor = ground + new Vector2(10f, 10f) * DanmakuOrangeSoulAssets.PixelScale;
        PlaceOrigin(_shadow, texture, anchor, texture.GetSize() * 0.5f, gm, DanmakuOrangeSoulAssets.ShadowTint);
    }

    private static void PresentTrails(DanmakuSoul soul, float fraction)
    {
        var view = (soul.Node.GetParent() as Control)?.Size ?? Vector2.Zero;
        var fx = _fxRoot != null && GodotObject.IsInstanceValid(_fxRoot) ? _fxRoot.Position : Vector2.Zero;
        for (var a = 0; a < TrailCount; a++)
        {
            var trail = Trails[a];
            if (trail == null || !GodotObject.IsInstanceValid(trail))
                continue;

            if (!_drawAfterimages)
            {
                trail.Visible = false;
                continue;
            }

            if (a > 0)
            {
                var dxDr = Mathf.Abs(_prev[a].X - _prev[a - 1].X) / DanmakuOrangeSoulAssets.PixelScale;
                if (dxDr < 1f)
                {
                    trail.Visible = false;
                    continue;
                }
            }

            var drawn = new Vector2(
                Mathf.Lerp(_prevFrom[a].X, _prev[a].X, fraction),
                Mathf.Lerp(_prevFrom[a].Y, _prev[a].Y, fraction));
            var texture = DanmakuOrangeSoulAssets.HeartWhite((int)_imageIndex) ?? DanmakuOrangeSoulAssets.HeartWhite(0);
            var local = drawn - soul.Node.Position - fx;
            if (view != Vector2.Zero && (drawn.X < -48f || drawn.X > view.X + 48f))
            {
                trail.Visible = false;
                continue;
            }

            var alpha = 0.55f - a * 0.05f;
            Show(trail, texture, local, HeartDrawSize, DanmakuOrangeSoulAssets.GmOrange with { A = alpha }, texture != null);
        }
    }

    private static void SpawnLanding(DanmakuSoul soul)
    {
        var parent = soul.Node.GetParent() as Control;
        if (parent == null)
            return;

        var scale = DanmakuOrangeSoulAssets.PixelScale;
        var corner = soul.Node.Position + HeartTopLeft + new Vector2(20f, 20f) * scale;
        var count = Rng.RandiRange(5, 10);
        for (var i = 0; i < count; i++)
        {
            var dir = 45f + Rng.RandfRange(-20f, 20f);
            var speed = (16f + Rng.Randf() * 12f) * scale;
            var rad = Mathf.DegToRad(dir);
            var velocity = new Vector2(Mathf.Cos(rad), -Mathf.Sin(rad)) * speed;
            var gravity = (0.5f + Rng.Randf() * 0.5f) * scale;
            var accel = 0.9f - Rng.Randf() * 0.1f;
            var shrink = 0.05f + Rng.Randf() * 0.05f;
            var at = corner + new Vector2(Rng.RandfRange(-48f, 0f), Rng.RandfRange(-12f, 12f)) * scale;
            Bursts.Add(Burst.Sparkle(parent, at, velocity, gravity, accel, shrink));
        }

        for (var a = 0; a < 2; a++)
            Bursts.Add(Burst.Ripple(parent, corner, 2f + a * 2f));
    }

    /// <summary>飞入动画的落点：判定中心，和 <see cref="PlaceLogicPosition"/> 同一颗心。</summary>
    internal static Vector2 GetAppearCenterLocal(Vector2 interiorSize) =>
        LogicNodePosition(new Rect2(Vector2.Zero, interiorSize)) + DanmakuSoul.HitboxSize * 0.5f;

    /// <summary>出现结束时把逻辑坐标放到原作出生点，避免先落到几何中心再被拽走。</summary>
    internal static void PlaceLogicPosition(DanmakuSoul soul)
    {
        if (!GodotObject.IsInstanceValid(soul.Node))
            return;

        var bounds = soul.PlayableBounds;
        if (bounds.Size == Vector2.Zero && soul.Node.GetParent() is Control parent)
            bounds = new Rect2(Vector2.Zero, parent.Size);

        var node = LogicNodePosition(bounds);
        _nodeY = node.Y;
        _fromY = _nodeY;
        _toY = _nodeY;
        soul.Node.Position = node;
    }

    private static void WritePosition(DanmakuSoul soul)
    {
        if (_chargeType != 1)
            return;

        var x = _lockX ? LockedX(soul) : _nodeX;
        soul.Node.Position = new Vector2(x, _nodeY);
    }

    private static float LockedX(DanmakuSoul soul) =>
        HeartLeftIn(soul.PlayableBounds) - HeartTopLeft.X;

    private static Vector2 LogicNodePosition(Rect2 bounds) =>
        new(
            HeartLeftIn(bounds) - HeartTopLeft.X,
            ClampNodeY(bounds, bounds.GetCenter().Y - HeartTopLeft.Y));

    /// <summary>精灵左缘。原作 <c>scr_get_box(4) - 75</c>，按 640 宽画面的比例落到当前框。</summary>
    private static float HeartLeftIn(Rect2 bounds) =>
        bounds.Position.X + bounds.Size.X * (0.5f - SpawnLeftOfCenterDr / ReferenceCameraWidthDr);

    private static float ClampNodeY(DanmakuSoul soul, float y) => ClampNodeY(soul.PlayableBounds, y);

    private static float ClampNodeY(Rect2 bounds, float y)
    {
        var scale = DanmakuOrangeSoulAssets.PixelScale;
        var top = bounds.Position.Y + 5f * scale - HeartTopLeft.Y;
        var bottom = bounds.End.Y - 23f * scale - HeartTopLeft.Y;
        if (bottom < top)
            return (top + bottom) * 0.5f;

        return Mathf.Clamp(y, top, bottom);
    }

    private static Vector2 VisualOrigin(DanmakuSoul soul) =>
        soul.Node.Position + HeartTopLeft + new Vector2(0f, -_height * DanmakuOrangeSoulAssets.PixelScale);

    private static float Approach(float value, float target, float amount)
    {
        if (value < target)
            return Mathf.Min(value + amount, target);

        if (value > target)
            return Mathf.Max(value - amount, target);

        return value;
    }

    private static TextureRect MakeRect(Control parent, string name, int z)
    {
        var rect = new TextureRect
        {
            Name = name,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            ZIndex = z,
            Visible = false,
        };
        parent.AddChildSafely(rect);
        return rect;
    }

    private static void Show(TextureRect rect, Texture2D? texture, Vector2 topLeft, Vector2 size, Color modulate, bool visible)
    {
        if (!visible || texture == null)
        {
            rect.Visible = false;
            return;
        }

        rect.Texture = texture;
        rect.Position = topLeft;
        rect.Size = size;
        rect.Scale = Vector2.One;
        rect.Modulate = modulate;
        rect.Visible = true;
    }

    private static void PlaceOrigin(
        TextureRect rect,
        Texture2D texture,
        Vector2 anchor,
        Vector2 origin,
        Vector2 gmScale,
        Color modulate)
    {
        var display = gmScale * DanmakuOrangeSoulAssets.PixelScale;
        rect.Texture = texture;
        rect.Size = texture.GetSize();
        rect.Scale = display;
        rect.Position = anchor - origin * display;
        rect.Modulate = modulate;
        rect.Visible = true;
    }

    private static ShaderMaterial? FogMaterial()
    {
        if (_fog != null && GodotObject.IsInstanceValid(_fog))
            return _fog;

        var shader = new Shader
        {
            Code = """
                shader_type canvas_item;
                void fragment() {
                    vec4 tex = texture(TEXTURE, UV);
                    COLOR = vec4(1.0, 1.0, 0.0, tex.a * COLOR.a);
                }
                """,
        };
        _fog = new ShaderMaterial { Shader = shader };
        return _fog;
    }

    private static void ClearFx()
    {
        foreach (var burst in Bursts)
            burst.Free();
        Bursts.Clear();

        if (_fxRoot != null && GodotObject.IsInstanceValid(_fxRoot))
        {
            var soulNode = _fxRoot.GetParent();
            _fxRoot.QueueFree();
            if (soulNode != null)
            {
                foreach (var child in soulNode.GetChildren())
                {
                    if (child is CanvasItem sprite && sprite.Name == "Sprite")
                        sprite.Visible = true;
                }
            }
        }

        _fxRoot = null;
        _outline = null;
        _heart = null;
        _slot = null;
        _pulse = null;
        _shadow = null;
        _dash = null;
        _dashFog = null;
        _heartFog = null;
        Array.Clear(Orbs);
        Array.Clear(Trails);
        _ready = false;
    }

    private sealed class Burst
    {
        private TextureRect? _rect;

        private Vector2 _velocity;

        private float _gravity;

        private float _accel = 1f;

        private float _shrink;

        private float _gmScale = 1f;

        private float _age;

        private float _life;

        private bool _sparkle;

        private float _growTo = 1f;

        private Vector2 _origin;

        internal static Burst Sparkle(
            Control parent,
            Vector2 at,
            Vector2 velocity,
            float gravity,
            float accel,
            float shrink)
        {
            var burst = new Burst
            {
                _velocity = velocity,
                _gravity = gravity,
                _accel = accel,
                _shrink = shrink,
                _sparkle = true,
                _life = 48f,
                _origin = new Vector2(7.5f, 7.5f),
            };
            burst.Attach(parent, at, DanmakuOrangeSoulAssets.Sparkle(0));
            return burst;
        }

        internal static Burst Ripple(Control parent, Vector2 at, float growTo)
        {
            var texture = DanmakuOrangeSoulAssets.Ripple(0);
            var burst = new Burst
            {
                _sparkle = false,
                _life = 16f,
                _gmScale = 0f,
                _growTo = growTo,
                _origin = texture?.GetSize() * 0.5f ?? Vector2.Zero,
            };
            burst.Attach(parent, at, texture);
            return burst;
        }

        internal bool Tick(float cameraPixels)
        {
            if (_rect == null || !GodotObject.IsInstanceValid(_rect))
                return false;

            _age += 1f;
            if (_sparkle)
            {
                _velocity *= _accel;
                _velocity.Y += _gravity;
                _rect.Position += _velocity + new Vector2(cameraPixels, 0f);
                _gmScale = Mathf.Max(0f, _gmScale - _shrink);
                var frame = DanmakuOrangeSoulAssets.Sparkle((int)_age);
                if (frame != null)
                    _rect.Texture = frame;
            }
            else
            {
                var u = Mathf.Clamp(_age / 16f, 0f, 1f);
                _gmScale = Mathf.Lerp(0f, _growTo, u);
                _rect.Position += new Vector2(cameraPixels, 0f);
                var alpha = Mathf.Lerp(1f, 0f, u);
                _rect.Modulate = DanmakuOrangeSoulAssets.SplashTint with { A = alpha };
            }

            var display = _gmScale * DanmakuOrangeSoulAssets.PixelScale;
            _rect.Scale = Vector2.One * display;
            if (_sparkle)
                _rect.Modulate = DanmakuOrangeSoulAssets.SplashTint;

            return _age < _life && _gmScale > 0.02f;
        }

        internal void Free()
        {
            if (_rect != null && GodotObject.IsInstanceValid(_rect))
                _rect.QueueFree();
            _rect = null;
        }

        private void Attach(Control parent, Vector2 anchor, Texture2D? texture)
        {
            if (texture == null)
                return;

            var display = _gmScale * DanmakuOrangeSoulAssets.PixelScale;
            _rect = new TextureRect
            {
                Name = _sparkle ? "Sparkle" : "Ripple",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                Size = texture.GetSize(),
                Scale = Vector2.One * Mathf.Max(display, 0.01f),
                Position = anchor - _origin * Mathf.Max(display, 0.01f),
                Modulate = DanmakuOrangeSoulAssets.SplashTint,
                ZIndex = 4,
            };
            parent.AddChildSafely(_rect);
        }
    }
}
