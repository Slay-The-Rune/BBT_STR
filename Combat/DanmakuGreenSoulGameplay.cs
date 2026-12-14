using BBT_STR.Combat.Patterns;
using BBT_STR.Powers;
using Godot;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>绿魂护盾朝向（仅展示/跟转，碰撞以本机为准）。</summary>
internal struct DanmakuGreenShieldMessage : INetMessage, IPacketSerializable
{
    internal ushort IdealDirDegrees;

    public readonly bool ShouldBroadcast => true;

    public readonly bool ShouldBuffer => false;

    public readonly NetTransferMode Mode => NetTransferMode.Reliable;

    public readonly LogLevel LogLevel => LogLevel.Debug;

    public readonly void Serialize(PacketWriter writer) =>
        writer.WriteUShort(IdealDirDegrees, 9);

    public void Deserialize(PacketReader reader) =>
        IdealDirDegrees = reader.ReadUShort(9);
}

/// <summary>绿魂参考线：八边形与正方形并列，盾沿当前形状外围转动。</summary>
internal enum DanmakuGreenSoulGuideShape
{
    Octagon,
    Square,
    Pong,
}

/// <summary>
/// 绿魂玩法：魂心锁框心，方向键转盾挡弹（对齐 Deltarune <c>obj_spearblocker</c>）。
/// <c>gshield</c> 为 64×64、盾面在右侧，绕魂心旋转。
/// </summary>
internal static class DanmakuGreenSoulGameplay
{
    private const float DrFramesPerSecond = 30f;

    private const float TurnCatchupPerFrame = 0.666f;

    private const float DefaultDirDegrees = 90f;

    private const float ShieldFadePerFrame = 0.2f;

    private const float JustFlashStart = 1.8f;

    private const float JustFlashStep = 0.5f;

    private const float BumpPx = 2f;

    /// <summary>相对 64×64 贴图中心 (32,32) 的不透明条中心。</summary>
    private static readonly Vector2 ShieldBarLocalOffset = new(23f, -0.5f);

    private static readonly Vector2 ShieldBarSize = new(17f, 64f);

    // 原作 64px 盾图以 (32,32) 为轴，八向形态轴点向左偏 5px，盾面切向缩到 60%。
    private static float OrbitOffset => _guideShape == DanmakuGreenSoulGuideShape.Octagon ? 5f : 0f;
    private static float TangentialScale => _guideShape == DanmakuGreenSoulGuideShape.Octagon ? 0.6f : 1f;

    // 原作心形 20px，本项目绿魂为 40px：盾、轨道与碰撞统一用 2 倍。
    // 乒乓球没有环魂轨道，其紧框平台尺寸由该招单独设计。
    internal static float ShieldPixelScale => _guideShape == DanmakuGreenSoulGuideShape.Pong ? 1f : 2f;
    internal static Vector2 ShieldSpriteScale => new(ShieldPixelScale, TangentialScale * ShieldPixelScale);
    internal static float ShieldApproachRadius => (ShieldBarLocalOffset.X + OrbitOffset) * ShieldPixelScale;
    internal static float ShieldOuterRadius => ShieldApproachRadius
        + (ShieldBarSize.X * 0.5f + _bump) * ShieldPixelScale;

    private const float GuideLinePx = 2f;

    private static readonly Color GuideColor = new("00c800");

    private static INetGameService? _registeredNetService;

    private static Callable? _processFrameCallable;

    private static ulong _lastTickMsec;

    private static float _dirDegrees = DefaultDirDegrees;

    private static float _idealDirDegrees = DefaultDirDegrees;

    private static float _shieldAlpha;

    private static float _justFlash;
    private static float _perfectFrames;
    private static Vector2 _previousInput;
    internal static bool PerfectWindowOpen => _perfectFrames > 0f;

    private static float _bump;

    private static bool _frameConnected;

    private static Control? _shieldRoot;

    private static TextureRect? _shield;

    private static Control? _guideRoot;

    private static DanmakuGreenSoulGuideShape _guideShape = DanmakuGreenSoulGuideShape.Octagon;

    private static DanmakuGreenSoulGuideShape _builtGuideShape = DanmakuGreenSoulGuideShape.Octagon;

    private static ulong? _shieldSoulNetId;

    private static ushort _lastBroadcastIdeal = ushort.MaxValue;

    internal static bool IsActive =>
        DanmakuSoulColorOverride.TryGetActive(out var color) && color == DanmakuSoulColor.Green;

    internal static DanmakuGreenSoulGuideShape GuideShape => _guideShape;
    internal static Vector2 ShieldFacing => DirToScreen(_dirDegrees);
    internal static Vector2 IntendedFacing => DirToScreen(_idealDirDegrees);

    /// <summary>供后续弹幕选用正方形参考线；测试 <c>dm 1001 0</c> 在开阶段已设好。正方形仅四向。</summary>
    internal static void SetGuideShape(DanmakuGreenSoulGuideShape shape)
    {
        _guideShape = shape;
        _perfectFrames = 0f;
        _previousInput = Vector2.Zero;
        if (shape == DanmakuGreenSoulGuideShape.Pong)
            _dirDegrees = _idealDirDegrees = 180f; // 左侧真身发球。
        else
            SnapCurrentDirsToAllowed();
    }

    internal static void Register() => EnsureNetHandlerRegistered();

    internal static void EnsureNetHandlerRegistered() => TryRegisterNetHandler(force: false);

    internal static void ClearNetHandlerBinding()
    {
        var service = _registeredNetService;
        _registeredNetService = null;
        service?.UnregisterMessageHandler<DanmakuGreenShieldMessage>(OnShieldMessage);
    }

    internal static void Reset()
    {
        SetFrameSignalConnected(false);
        ClearShieldVisual();
        _dirDegrees = DefaultDirDegrees;
        _idealDirDegrees = DefaultDirDegrees;
        _shieldAlpha = 0f;
        _justFlash = 0f;
        _perfectFrames = 0f;
        _previousInput = Vector2.Zero;
        _bump = 0f;
        _lastBroadcastIdeal = ushort.MaxValue;
        _lastTickMsec = 0;
        _guideShape = DanmakuGreenSoulGuideShape.Octagon;
        _builtGuideShape = DanmakuGreenSoulGuideShape.Octagon;
    }

    internal static void OnPhaseEntered()
    {
        if (!IsActive)
        {
            Reset();
            return;
        }

        _guideShape = ResolveGuideShapeFromDebug();
        SnapCurrentDirsToAllowed();

        if (_frameConnected)
            return;

        _dirDegrees = DefaultDirDegrees;
        _idealDirDegrees = DefaultDirDegrees;
        _shieldAlpha = 0f;
        _justFlash = 0f;
        _perfectFrames = 0f;
        _previousInput = Vector2.Zero;
        _bump = 0f;
        _lastBroadcastIdeal = ushort.MaxValue;
        SetFrameSignalConnected(true);
        EnsureNetHandlerRegistered();
    }

    internal static void PresentIntroShield(DanmakuSoul soul, float degrees, float opacity)
    {
        _dirDegrees = _idealDirDegrees = degrees;
        _shieldAlpha = opacity;
        EnsureShield(soul);
        UpdateShieldTransform(soul);
    }

    internal static bool IntersectsShield(DanmakuBullet bullet)
    {
        if (!IsActive || !CanBlock(bullet))
            return false;

        if (!TryGetShieldObb(out var center, out var size, out var rotation))
            return false;

        return DanmakuRotatedHitbox.IntersectsAabb(center, size, rotation, bullet.GetHitbox());
    }

    /// <summary>护盾是否挡住这块区域。紧绕藤蔓按藤段询问，挡住的那一段不判伤，藤本身不消失。</summary>
    internal static bool ShieldCovers(Rect2 aabb)
    {
        if (!IsActive || aabb.Size == Vector2.Zero)
            return false;

        if (!TryGetShieldObb(out var center, out var size, out var rotation))
            return false;

        return DanmakuRotatedHitbox.IntersectsAabb(center, size, rotation, aabb);
    }

    /// <summary>护盾挡住藤段时给一次格挡反馈。调用方保证每根藤只进一次。</summary>
    internal static void NotifyShieldBlock(float grazePoints, bool? perfect = null)
    {
        if (!IsActive)
            return;

        PlayBlockFeedback(perfect ?? PerfectWindowOpen);

        var netId = DanmakuGreenSoulTurn.SoloNetId ?? LocalContext.NetId;
        if (grazePoints <= 0f || netId is not ulong id)
            return;

        DanmakuTensionPoints.AddInternal(
            BetPower.ApplyGrazeBonus(DanmakuGraze.FirstEntryTp(grazePoints), id),
            id);
    }

    // Echo the two followers' high five. No second parry, sound, or TP award.
    internal static void EchoOverheadClap()
    {
        if (!IsActive || _guideShape != DanmakuGreenSoulGuideShape.Square || ShieldFacing.Y > -0.71f) return;
        _bump = BumpPx * 3;
        _justFlash = JustFlashStart;
    }

    private static void PlayBlockFeedback(bool perfect)
    {
        if (!perfect)
        {
            DanmakuCombatSounds.PlayGreenBlock();
            return;
        }

        _justFlash = JustFlashStart;
        DanmakuCombatSounds.PlayPerfectBlock();
        var soul = DanmakuGreenSoulTurn.FindActiveSoul();
        if (soul?.Node.GetParent() is CanvasItem parent)
            DanmakuGreenParryStars.Spawn(parent, soul.GetHitbox().GetCenter(),
                DirToScreen(_dirDegrees), DirToScreen(_idealDirDegrees));
    }

    internal static void CollectDebugHitboxes(Action<Rect2> add)
    {
        if (!IsActive || !TryGetShieldObb(out var center, out var size, out var rotation))
            return;

        add(DanmakuRotatedHitbox.GetEnclosingAabb(center, size, rotation));
    }

    internal static int DestroyBlockedBullets(DanmakuBulletField field)
    {
        if (!IsActive || !TryGetShieldObb(out var center, out var size, out var rotation))
            return 0;

        var awarded = 0f;
        var destroyed = field.DestroyBulletsWhere(
            bullet =>
            {
                if (bullet.FogmogContact != null && DanmakuGreenSoulTurn.FindActiveSoul()?.IsBoundToLocalPlayer() != true)
                    return false;
                if (bullet.Indestructible || !CanBlock(bullet))
                    return false;

                return DanmakuRotatedHitbox.IntersectsAabb(center, size, rotation, bullet.GetHitbox());
            },
            bullet =>
            {
                awarded += DanmakuGraze.FirstEntryTp(bullet.GrazePoints);
                if (bullet.FogmogContact is { } fogmog)
                    fogmog.NotifyBlocked();
                PlayBlockFeedback(PerfectWindowOpen);
            });

        if (destroyed > 0)
        {
            var netId = DanmakuGreenSoulTurn.SoloNetId ?? LocalContext.NetId;
            if (awarded > 0f && netId is ulong id)
                DanmakuTensionPoints.AddInternal(BetPower.ApplyGrazeBonus(awarded, id), id);
        }

        return destroyed;
    }

    private static bool CanBlock(DanmakuBullet bullet) =>
        bullet.TypeId switch
        {
            DanmakuRotatingSlashBeamBullet.TypeId => false,
            DanmakuCubexLaserBullet.TypeId => false,
            DanmakuShrinkWaveBullet.TypeId => false,
            DanmakuMaggotSurgeBullet.VolumeTypeId => false,
            DanmakuVantomLanceZone.TypeId => false,
            DanmakuMawlerStrikeBullet.TypeId => false,
            DanmakuNibbitScratchBullet.TypeId => false,
            DanmakuRubyRaiderBullets.FistTypeId => false,
            DanmakuRubyRaiderBullets.DashTypeId => false,
            DanmakuSlimeTackleBullet.TypeId => false,
            DanmakuSlimeTwigBullet.TypeId => false,
            DanmakuSlimeGoopBullet.TypeId => DanmakuSlimeGoopBullet.CanGreenBlock(bullet),
            DanmakuVineShamblerGraspingVinesBullet.TypeId => false,
            DanmakuSlitheringStranglerBullets.TailTypeId => false,
            DanmakuSlitheringStranglerPiston.TypeId => false,
            _ => true,
        };

    private static void OnProcessFrameSignal()
    {
        if (!IsActive)
        {
            Reset();
            return;
        }

        var now = Time.GetTicksMsec();
        var delta = _lastTickMsec == 0 ? 1.0 / 60.0 : Math.Min(0.1, (now - _lastTickMsec) / 1000.0);
        _lastTickMsec = now;
        Tick(delta);
    }

    private static void Tick(double delta)
    {
        var soul = DanmakuGreenSoulTurn.FindActiveSoul();
        if (soul == null || !GodotObject.IsInstanceValid(soul.Node))
            return;

        if (soul.ScriptedMotion && !soul.AllowScriptedShieldInput)
            return;

        if (DanmakuTimeStopController.IsActive || DanmakuDeathPresentationGate.IsBlocking) return;
        _perfectFrames = Mathf.Max(0f, _perfectFrames - (float)delta * DrFramesPerSecond);
        soul.SnapToPlayableCenter();
        ApplyHeartTexture(soul);

        if (soul.IsBoundToLocalPlayer() && soul.ParticipatesInDanmaku)
            ApplyInput(DanmakuInput.ReadMoveDirection());

        TickRotation(delta);
        TickVisuals(delta);
        EnsureShield(soul);
        UpdateShieldTransform(soul);
        TryBroadcastIdeal();
    }

    private static void ApplyInput(Vector2 move)
    {
        if (_guideShape == DanmakuGreenSoulGuideShape.Pong)
            move.Y = 0f;
        var pressedX = move.X != 0f && move.X != _previousInput.X;
        var pressedY = move.Y != 0f && move.Y != _previousInput.Y;
        _previousInput = move;
        if (move == Vector2.Zero) return;

        var direction = SnapAllowedDir(Mathf.RadToDeg(Mathf.Atan2(-move.Y, move.X)));
        var changed = !Mathf.IsEqualApprox(direction, _idealDirDegrees);
        if (pressedX || pressedY || changed)
            _perfectFrames = pressedX && pressedY && !changed ? 6f : 4f;
        Face(direction);
    }

    private static void Face(float direction)
    {
        if (!Mathf.IsEqualApprox(direction, _idealDirDegrees))
        {
            _bump = BumpPx;
            DanmakuCombatSounds.PlayShieldTurn();
        }
        _idealDirDegrees = direction;
        if (_guideShape == DanmakuGreenSoulGuideShape.Pong)
            _dirDegrees = direction;
    }

    internal static bool PongShieldFaces(bool left)
    {
        ApplyInput(DanmakuInput.ReadMoveDirection());
        return _dirDegrees == (left ? 180f : 0f);
    }

    internal static float PongShieldHalfHeight => ShieldBarSize.Y * 0.5f;
    internal static float PongShieldReach => ShieldBarLocalOffset.X + ShieldBarSize.X * 0.5f;

    private static void TickRotation(double delta)
    {
        var frame = (float)(delta * DrFramesPerSecond);
        var remaining = ShortestDelta(_dirDegrees, _idealDirDegrees);
        if (Mathf.Abs(remaining) <= 1.5f * frame)
        {
            _dirDegrees = _idealDirDegrees;
            return;
        }

        var catchup = 1f - MathF.Pow(1f - TurnCatchupPerFrame, frame);
        _dirDegrees = Mathf.PosMod(_dirDegrees + remaining * catchup, 360f);
    }

    private static void TickVisuals(double delta)
    {
        var frame = (float)(delta * DrFramesPerSecond);
        if (_shieldAlpha < 1f)
            _shieldAlpha = Mathf.Min(1f, _shieldAlpha + ShieldFadePerFrame * frame);

        if (_justFlash > 0f)
            _justFlash = Mathf.Max(0f, _justFlash - JustFlashStep * frame);

        if (_bump > 0f)
            _bump = Mathf.Max(0f, _bump - frame);
    }

    private static void ApplyHeartTexture(DanmakuSoul soul)
    {
        var heart = DanmakuGreenSoulAssets.Heart;
        if (heart != null)
            soul.ApplyExternalSoulTexture(heart);
    }

    private static void EnsureShield(DanmakuSoul soul)
    {
        var texture = DanmakuGreenSoulAssets.Shield;
        if (texture == null)
            return;

        if (_shieldRoot != null
            && GodotObject.IsInstanceValid(_shieldRoot)
            && _shieldSoulNetId == soul.BoundPlayerNetId
            && _shieldRoot.GetParent() == soul.Node
            && _shield != null
            && GodotObject.IsInstanceValid(_shield)
            && _guideRoot != null
            && GodotObject.IsInstanceValid(_guideRoot)
            && _builtGuideShape == _guideShape)
            return;

        ClearShieldVisual();

        var texSize = texture.GetSize();
        var root = new Control
        {
            Name = "GreenShield",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 1,
        };
        var guide = CreateGuide(_guideShape);
        root.AddChildSafely(guide);
        var sprite = new TextureRect
        {
            Name = "Sprite",
            Material = new ShaderMaterial { Shader = new Shader { Code = """
                shader_type canvas_item;
                uniform float flash = 0.0;
                void fragment() { COLOR.rgb = mix(COLOR.rgb, vec3(1.0), flash); }
                """ } },
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Keep,
            Size = texSize,
            PivotOffset = texSize * 0.5f,
            ZIndex = 1,
        };
        root.AddChildSafely(sprite);
        soul.Node.AddChildSafely(root);
        _shieldRoot = root;
        _shield = sprite;
        _guideRoot = guide;
        _builtGuideShape = _guideShape;
        _shieldSoulNetId = soul.BoundPlayerNetId;
    }

    private static Control CreateGuide(DanmakuGreenSoulGuideShape shape)
    {
        if (shape == DanmakuGreenSoulGuideShape.Pong)
            return new Control { MouseFilter = Control.MouseFilterEnum.Ignore };

        var sides = shape == DanmakuGreenSoulGuideShape.Square ? 4 : 8;
        var guide = new Control
        {
            Name = shape == DanmakuGreenSoulGuideShape.Square ? "GuideSquare" : "GuideOctagon",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 0,
        };

        var apothem = (30f + OrbitOffset) * ShieldPixelScale;
        var line = GuideLinePx;
        var side = 2f * apothem * Mathf.Tan(Mathf.Pi / sides) + line;
        var step = 360f / sides;
        for (var i = 0; i < sides; i++)
        {
            var angleDeg = i * step;
            var rad = Mathf.DegToRad(angleDeg);
            var mid = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * apothem;
            var rect = new ColorRect
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Color = GuideColor,
                Size = new Vector2(side, line),
                PivotOffset = new Vector2(side * 0.5f, line * 0.5f),
            };
            rect.Position = mid - rect.PivotOffset;
            rect.RotationDegrees = angleDeg + 90f;
            guide.AddChildSafely(rect);
        }

        return guide;
    }

    private static void UpdateShieldTransform(DanmakuSoul soul)
    {
        if (_shield == null || !GodotObject.IsInstanceValid(_shield) || _shieldRoot == null)
            return;

        var hitbox = soul.GetHitbox();
        var centerInNode = hitbox.GetCenter() - soul.Node.Position;
        var texSize = _shield.Size;
        var facing = DirToScreen(_dirDegrees);
        var orbit = facing * ((OrbitOffset + _bump) * ShieldPixelScale);

        _shieldRoot.Position = Vector2.Zero;
        _shieldRoot.Modulate = new Color(1f, 1f, 1f, _shieldAlpha);
        if (_guideRoot != null && GodotObject.IsInstanceValid(_guideRoot))
            _guideRoot.Position = centerInNode;

        _shield.Position = centerInNode - texSize * 0.5f + orbit;
        _shield.Scale = ShieldSpriteScale;
        _shield.RotationDegrees = -_dirDegrees;
        _shield.Modulate = Colors.White;
        if (_shield.Material is ShaderMaterial flash)
            flash.SetShaderParameter("flash", Mathf.Min(1f, _justFlash));
    }

    private static bool TryGetShieldObb(out Vector2 center, out Vector2 size, out float rotation)
    {
        center = default;
        size = new Vector2(ShieldBarSize.X, ShieldBarSize.Y * TangentialScale) * ShieldPixelScale;
        rotation = 0f;

        var soul = DanmakuGreenSoulTurn.FindActiveSoul();
        if (soul == null || !GodotObject.IsInstanceValid(soul.Node) || !soul.Node.Visible)
            return false;

        rotation = Mathf.DegToRad(-_dirDegrees);
        var soulCenter = soul.GetHitbox().GetCenter();
        var facing = DirToScreen(_dirDegrees);
        var local = (new Vector2(ShieldBarLocalOffset.X, ShieldBarLocalOffset.Y * TangentialScale) * ShieldPixelScale).Rotated(rotation);
        center = soulCenter + local + facing * ((OrbitOffset + _bump) * ShieldPixelScale);
        return true;
    }

    private static DanmakuGreenSoulGuideShape ResolveGuideShapeFromDebug()
    {
        if (DanmakuPhase.WorkOpenConfig?.SquareShield == true)
            return DanmakuGreenSoulGuideShape.Square;

        if (DanmakuDebugOverride.TryPeekConsumed(out var patternId, out _)
            && patternId == DanmakuGreenSoulTestPattern.SquarePatternId)
            return DanmakuGreenSoulGuideShape.Square;

        return DanmakuGreenSoulGuideShape.Octagon;
    }

    private static void SnapCurrentDirsToAllowed()
    {
        _idealDirDegrees = SnapAllowedDir(_idealDirDegrees);
        _dirDegrees = SnapAllowedDir(_dirDegrees);
    }

    /// <summary>八边形 8 向（含对角）；正方形只吸附到上下左右。</summary>
    private static float SnapAllowedDir(float degrees)
    {
        var step = _guideShape == DanmakuGreenSoulGuideShape.Square ? 90f : 45f;
        return Mathf.PosMod(Mathf.Round(degrees / step) * step, 360f);
    }

    private static Vector2 DirToScreen(float dirDegrees)
    {
        var radians = Mathf.DegToRad(dirDegrees);
        return new Vector2(Mathf.Cos(radians), -Mathf.Sin(radians));
    }

    private static float ShortestDelta(float from, float to)
    {
        var delta = Mathf.PosMod(to - from + 180f, 360f) - 180f;
        return delta;
    }

    private static void ClearShieldVisual()
    {
        if (_shieldRoot != null && GodotObject.IsInstanceValid(_shieldRoot))
            _shieldRoot.QueueFree();

        _shieldRoot = null;
        _shield = null;
        _guideRoot = null;
        _shieldSoulNetId = null;
    }

    private static void TryBroadcastIdeal()
    {
        var soul = DanmakuGreenSoulTurn.FindActiveSoul();
        if (soul == null || !soul.IsBoundToLocalPlayer() || !soul.ParticipatesInDanmaku)
            return;

        if (!IsMultiplayer())
            return;

        var quantized = (ushort)Mathf.RoundToInt(Mathf.PosMod(_idealDirDegrees, 360f));
        if (quantized == _lastBroadcastIdeal)
            return;

        _lastBroadcastIdeal = quantized;
        EnsureNetHandlerRegistered();
        var netService = RunManager.Instance?.NetService;
        if (netService is not { IsConnected: true })
            return;

        netService.SendMessage(new DanmakuGreenShieldMessage { IdealDirDegrees = quantized });
    }

    private static void OnShieldMessage(DanmakuGreenShieldMessage message, ulong senderId)
    {
        if (LocalContext.NetId == senderId)
            return;

        if (DanmakuGreenSoulTurn.SoloNetId is ulong solo && senderId != solo)
            return;

        if (_guideShape == DanmakuGreenSoulGuideShape.Pong && message.IdealDirDegrees is not (0 or 180))
            return;
        var direction = SnapAllowedDir(message.IdealDirDegrees % 360);
        if (!Mathf.IsEqualApprox(direction, _idealDirDegrees))
            _perfectFrames = 4f;
        Face(direction);
    }

    private static bool IsMultiplayer() =>
        RunManager.Instance?.NetService.Type.IsMultiplayer() == true;

    private static void TryRegisterNetHandler(bool force)
    {
        var netService = RunManager.Instance?.NetService;
        if (!force && ReferenceEquals(_registeredNetService, netService))
            return;

        ClearNetHandlerBinding();
        if (netService == null)
            return;

        netService.RegisterMessageHandler<DanmakuGreenShieldMessage>(OnShieldMessage);
        _registeredNetService = netService;
    }

    private static void SetFrameSignalConnected(bool connected)
    {
        var tree = Engine.GetMainLoop() as SceneTree;
        if (tree == null)
            return;

        _processFrameCallable ??= Callable.From(OnProcessFrameSignal);

        if (connected)
        {
            _lastTickMsec = 0;
            if (!_frameConnected)
            {
                if (!tree.IsConnected(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value))
                    tree.Connect(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value);
                _frameConnected = true;
            }

            return;
        }

        if (_frameConnected
            && tree.IsConnected(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value))
            tree.Disconnect(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value);

        _frameConnected = false;
    }
}
