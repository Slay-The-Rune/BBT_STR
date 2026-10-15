using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// 青色魂：红魂式移动 × 倍率；Z 发动共用时停（1 次 / 1.8s）。
/// Intro 阶段展示黄魂满蓄式外圈残影；Hold 自由段不显示。
/// </summary>
internal static class DanmakuCyanSoulGameplay
{
    internal const float SpeedWithCharge = 0.8f;
    internal const float SpeedSpent = 1.1f;

    private const float GhostAlpha = 0.3f;

    private static int _charges = 1;
    private static bool _timeStopKeyWasDown;
    private static int _lastHeartCharges = int.MinValue;

    private static Control? _introGhostRoot;
    private static TextureRect? _introGhostA;
    private static TextureRect? _introGhostB;
    private static float _introGhostElapsed;

    internal static bool IsActive =>
        DanmakuSoulColorOverride.TryGetActive(out var color) && color == DanmakuSoulColor.Cyan;

    internal static int Charges => _charges;

    internal static void Reset()
    {
        _charges = 1;
        _timeStopKeyWasDown = false;
        _lastHeartCharges = int.MinValue;
        ClearTimeStopIntroGhosts();
        DanmakuTimeStopController.ForceEnd();
    }

    /// <summary>远端广播发动时停时同步耗尽本地次数与贴图。</summary>
    internal static void NotifyRemoteTimeStopConsumed()
    {
        if (_charges <= 0)
            return;

        _charges = 0;
        RefreshAllCyanTextures();
    }

    /// <summary>时停 Intro 开始：挂上黄魂满蓄同款双层外圈残影。</summary>
    internal static void BeginTimeStopIntroGhosts()
    {
        ClearTimeStopIntroGhosts();
        _introGhostElapsed = 0f;

        var soul = FindLocalCyanSoul();
        if (soul == null || !GodotObject.IsInstanceValid(soul.Node))
            return;

        var texture = DanmakuCyanSoulAssets.HeartForCharges(1) // 用有充能外形（frame 0）
                      ?? DanmakuCyanSoulAssets.HeartForCharges(_charges);
        if (texture == null)
            return;

        var root = new Control
        {
            Name = "CyanTimeStopIntroGhosts",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = -1,
            ProcessMode = Node.ProcessModeEnum.Always,
        };
        soul.Node.AddChildSafely(root);
        _introGhostRoot = root;
        _introGhostA = CreateGhost(root, "IntroGhostA");
        _introGhostB = CreateGhost(root, "IntroGhostB");
        UpdateIntroGhostsVisual(texture);
    }

    internal static void TickTimeStopIntroGhosts(float delta)
    {
        if (_introGhostRoot == null || !GodotObject.IsInstanceValid(_introGhostRoot))
            return;

        _introGhostElapsed += delta;
        var texture = DanmakuCyanSoulAssets.HeartForCharges(1)
                      ?? DanmakuCyanSoulAssets.HeartForCharges(_charges);
        if (texture == null)
            return;

        UpdateIntroGhostsVisual(texture);
    }

    internal static void ClearTimeStopIntroGhosts()
    {
        if (_introGhostRoot != null && GodotObject.IsInstanceValid(_introGhostRoot))
            _introGhostRoot.QueueFree();

        _introGhostRoot = null;
        _introGhostA = null;
        _introGhostB = null;
        _introGhostElapsed = 0f;
    }

    internal static void Tick(DanmakuSoul soul, double delta)
    {
        if (!IsActive || !soul.ParticipatesInDanmaku || !soul.IsBoundToLocalPlayer())
            return;

        UpdateHeartTexture(soul);
        TryActivateTimeStop(soul);

        if (!DanmakuTimeStopController.IsActive || DanmakuTimeStopController.AllowsSoulMovement)
            TickMovement(soul, delta);
    }

    private static void TryActivateTimeStop(DanmakuSoul soul)
    {
        if (DanmakuTimeStopController.IsActive)
            return;

        var down = DanmakuInput.IsTimeStopHeld();
        if (!down)
        {
            _timeStopKeyWasDown = false;
            return;
        }

        if (_timeStopKeyWasDown)
            return;

        _timeStopKeyWasDown = true;
        if (_charges <= 0)
            return;

        _charges = 0;
        UpdateHeartTexture(soul);
        RefreshAllCyanTextures();

        var center = soul.GetGlobalHitboxCenter();
        DanmakuTimeStopController.TryBeginFromLocal(center, DanmakuTimeStopController.DefaultDurationSeconds);
    }

    private static void TickMovement(DanmakuSoul soul, double delta)
    {
        var speed = soul.GetColorScaledMoveSpeedPxPerSec(GetSpeedMultiplier());
        if (DanmakuInkletSlip.TryMove(soul, speed, (float)delta))
        {
            ClampSoul(soul);
            return;
        }

        var direction = DanmakuInput.ReadMoveDirection();
        if (direction == Vector2.Zero)
            return;

        soul.Node.Position += direction.Normalized() * speed * (float)delta;
        ClampSoul(soul);
    }

    private static float GetSpeedMultiplier() => _charges > 0 ? SpeedWithCharge : SpeedSpent;

    private static void ClampSoul(DanmakuSoul soul)
    {
        if (soul.HasPolygonPlayable)
        {
            soul.ClampPolygonPlayable();
            return;
        }

        var allowed = soul.GetAllowedNodePositionRectFor(soul.GetPlayableClampBoundsInNode());
        var pos = soul.Node.Position;
        pos.X = Mathf.Clamp(pos.X, allowed.Position.X, allowed.End.X);
        pos.Y = Mathf.Clamp(pos.Y, allowed.Position.Y, allowed.End.Y);
        soul.Node.Position = pos;
    }

    private static void UpdateHeartTexture(DanmakuSoul soul)
    {
        if (_lastHeartCharges == _charges)
            return;

        var texture = DanmakuCyanSoulAssets.HeartForCharges(_charges);
        if (texture == null)
            return;

        soul.ApplyExternalSoulTexture(texture);
        _lastHeartCharges = _charges;
    }

    private static void RefreshAllCyanTextures()
    {
        _lastHeartCharges = int.MinValue;
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var texture = DanmakuCyanSoulAssets.HeartForCharges(_charges);
        if (texture == null)
            return;

        foreach (var soul in arena.Souls)
        {
            if (GodotObject.IsInstanceValid(soul.Node))
                soul.ApplyExternalSoulTexture(texture);
        }

        _lastHeartCharges = _charges;
    }

    private static DanmakuSoul? FindLocalCyanSoul()
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return null;

        foreach (var soul in arena.Souls)
        {
            if (soul.ParticipatesInDanmaku && soul.IsBoundToLocalPlayer())
                return soul;
        }

        return null;
    }

    private static TextureRect CreateGhost(Control root, string name)
    {
        var ghost = new TextureRect
        {
            Name = name,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Keep,
            Modulate = new Color(1f, 1f, 1f, GhostAlpha),
            Visible = false,
            ZIndex = 0,
            ProcessMode = Node.ProcessModeEnum.Always,
        };
        root.AddChildSafely(ghost);
        return ghost;
    }

    private static void UpdateIntroGhostsVisual(Texture2D texture)
    {
        // 对齐黄魂满蓄：nolimit/10、/14 的 sin 波；用秒×60 近似 DR 帧。
        var nolimit = _introGhostElapsed * 60f;
        var pivot = DanmakuSoul.HitboxSize * 0.5f;
        var waveA = Mathf.Abs(Mathf.Sin(nolimit / 10f));
        var waveB = Mathf.Abs(Mathf.Sin(nolimit / 14f));
        PlaceGhostCentered(_introGhostA, texture, pivot, 1.05f + waveA);
        PlaceGhostCentered(_introGhostB, texture, pivot, 1.25f + waveB);
    }

    private static void PlaceGhostCentered(
        TextureRect? ghost,
        Texture2D texture,
        Vector2 pivot,
        float scale)
    {
        if (ghost == null || !GodotObject.IsInstanceValid(ghost))
            return;

        var texSize = texture.GetSize();
        ghost.Texture = texture;
        ghost.Size = texSize;
        ghost.PivotOffset = texSize * 0.5f;
        ghost.Scale = Vector2.One * scale;
        ghost.Position = pivot - texSize * 0.5f;
        ghost.Modulate = new Color(1f, 1f, 1f, GhostAlpha);
        ghost.Visible = true;
    }
}
