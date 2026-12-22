using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// 黄魂玩法：自由移动 + 点射与蓄力大招（对齐 Deltarune <c>color==1</c>）。
/// </summary>
internal static class DanmakuYellowSoulGameplay
{
    private static Session Data => SoulSimulation.State<Session>();

    private sealed class Session
    {
        internal float ZHold;
        internal float ZHoldF;
        internal float ChargeShotDelay;
        internal bool ShootWasDown;
        internal bool SharedPress;
        internal bool ChargeLoopStarted;
        internal bool Presentation;
        internal Vector2 Aim = Vector2.Right;
        internal Control? ChargeFxRoot;
        internal readonly TextureRect[] ChargeOrbs = new TextureRect[4];
        internal TextureRect? ChargeGhostA;
        internal TextureRect? ChargeGhostB;
        internal int LastHeartFrame = -1;
    }

    private const float DrFramesPerSecond = 60f;

    private const int MaxShots = 3;

    private const float ChargeStartHold = 50f;

    /// <summary>满蓄力阈值（DR 单位）；约 1 秒按住。</summary>
    private const float ChargeFullHold = 120f;

    private const float EarlyReleaseMinHold = 25f;

    private const float ChargeShotDelayFrames = 5f;

    private const float NormalShotSpeedPxPerSec = 480f;

    private const float BigShotStartSpeedPxPerSec = 240f;

    private const float BigShotAccelPxPerSecSq = 720f;

    /// <summary>把加长后的 <c>Data.ZHold</c> 映射回 DR 原版时间轴（满蓄 = 40）。</summary>
    private static float ZHoldDr => Data.ZHold * (40f / ChargeFullHold);

    /// <summary>
    /// 工程内 <c>yheart_charge</c> 已是 DR 7×7 ×4 的 28×28；
    /// GM <c>image_scale</c> 4→2 对应此处显示倍率 1→0.5。
    /// </summary>
    private const float ChargeSpriteBakeScale = 4f;

    private const float GhostAlpha = 0.3f;

    internal static bool IsActive =>
        DanmakuSoulColorOverride.TryGetActive(out var color) && color == DanmakuSoulColor.Yellow;

    /// <summary>
    /// 建筑师过场：不要求黄魂覆盖和弹幕参战，子弹朝 <paramref name="aim"/> 飞。
    /// 点射、蓄力、残影和音效仍走战斗同一套。
    /// </summary>
    internal static void BeginPresentation(Vector2 aim)
    {
        Reset();
        Data.Presentation = true;
        Data.Aim = aim.LengthSquared() > 0.0001f ? aim.Normalized() : Vector2.Up;
    }

    internal static void EndPresentation()
    {
        if (!Data.Presentation)
            return;

        Data.Presentation = false;
        Data.Aim = Vector2.Right;
        Reset();
        DanmakuYellowShotField.SetExternalParent(null);
    }

    internal static void Reset()
    {
        StopChargeLoop();
        Data.ZHold = 0f;
        Data.ZHoldF = 0f;
        Data.ChargeShotDelay = 0f;
        Data.ShootWasDown = Data.SharedPress = false;
        Data.ChargeLoopStarted = false;
        Data.LastHeartFrame = -1;
        ClearChargeFx();
        DanmakuYellowShotField.Clear();
        DanmakuGraze.SetTipRadians(0f);
        DanmakuGraze.SetLyingFlat(false);

        var arena = SoulSimulation.CurrentArena;
        if (arena != null)
        {
            foreach (var soul in arena.Souls)
            {
                soul.GrazeAppear.SetTipRadians(0f);
                soul.GrazeAppear.SetLyingFlat(false);
            }
        }
    }

    /// <summary>死亡碎裂前清掉蓄力残影/粒子，避免盖住红心与碎裂。</summary>
    internal static void ClearVisualsForDeath()
    {
        StopChargeLoop();
        Data.ZHold = 0f;
        Data.ZHoldF = 0f;
        Data.ChargeShotDelay = 0f;
        Data.ShootWasDown = Data.SharedPress = false;
        Data.ChargeLoopStarted = false;
        Data.LastHeartFrame = -1;
        ClearChargeFx();
    }

    internal static void Tick(DanmakuSoul soul, double delta)
    {
        if (!Data.Presentation && (!IsActive || !soul.ParticipatesInDanmaku || !soul.IsBoundToLocalPlayer()))
            return;

        if (!GodotObject.IsInstanceValid(soul.Node))
            return;

        EnsureChargeFx(soul);
        if (!Data.Presentation)
        {
            soul.GrazeAppear.SetLyingFlat(true);
            soul.GrazeAppear.SetTipRadians(0f);
            DanmakuGraze.SetLyingFlat(true);
            DanmakuGraze.SetTipRadians(0f);
        }

        var frame = (float)(delta * DrFramesPerSecond);
        if (Data.ChargeShotDelay > 0f)
            Data.ChargeShotDelay = Mathf.Max(0f, Data.ChargeShotDelay - frame);

        var shoot = DanmakuInput.IsShootHeld();
        var down = DanmakuInput.IsYellowChargeHeld();
        var pressed = shoot && !Data.ShootWasDown;
        var released = !down && Data.ZHold > 0;
        // A shared key keeps the original tap, early release and full charge timing.
        // A dedicated charge key alone never generates a normal shot.
        if (down && Data.ZHold == 0)
            Data.SharedPress = pressed;
        var holdAtRelease = Data.ZHold;

        if (down)
        {
            Data.ZHoldF += frame;
            Data.ZHold = Data.ZHoldF * 2f;

            if (!Data.ChargeLoopStarted && Data.ZHold >= ChargeStartHold)
            {
                BeginChargeLoop();
                Data.ChargeLoopStarted = true;
            }

            if (Data.ChargeLoopStarted)
                TickChargeLoopAudio((float)delta);
        }

        if ((pressed && holdAtRelease == 0)
            || (Data.SharedPress && released && holdAtRelease >= EarlyReleaseMinHold && holdAtRelease < ChargeFullHold))
            TryFireNormal(soul);

        if (released && holdAtRelease >= ChargeFullHold)
            TryFireBig(soul);

        if (!down)
        {
            if (Data.ZHold > 0f || Data.ChargeLoopStarted)
                StopChargeLoop();
            Data.ZHoldF = 0f;
            Data.ZHold = 0f;
            Data.ChargeLoopStarted = false;
            HideChargeVisuals();
        }

        Data.ShootWasDown = shoot;

        UpdateHeartFrame(soul);
        UpdateChargeFx(soul);
        DanmakuYellowShotField.Tick(delta);
    }

    private static void TryFireNormal(DanmakuSoul soul)
    {
        if (Data.ChargeShotDelay > 0f)
            return;

        if (DanmakuYellowShotField.ActiveCount >= MaxShots)
            return;

        DanmakuYellowShotField.Spawn(
            soul.GetHitbox().GetCenter(),
            Aim * NormalShotSpeedPxPerSec,
            big: false);
        DanmakuYellowSoulSounds.PlayHeartShot();
    }

    private static void TryFireBig(DanmakuSoul soul)
    {
        StopChargeLoop();
        Data.ChargeLoopStarted = false;
        DanmakuYellowSoulSounds.PlayChargeFire();

        DanmakuYellowShotField.Spawn(
            soul.GetHitbox().GetCenter(),
            Aim * BigShotStartSpeedPxPerSec,
            big: true,
            accelX: BigShotAccelPxPerSecSq);

        Data.ZHold = 0f;
        Data.ZHoldF = 0f;
        Data.ChargeShotDelay = ChargeShotDelayFrames;
        HideChargeVisuals();
    }

    private static Vector2 Aim => Data.Presentation ? Data.Aim : Vector2.Right;

    /// <summary>
    /// 当前蓄力 0–1（1 = 松手会打出大招）。建筑师 CG 的充能环只读它，不改射击判定。
    /// </summary>
    internal static float Charge01 =>
        ChargeFullHold <= 0f ? 0f : Mathf.Clamp(Data.ZHold / ChargeFullHold, 0f, 1f);

    private static void UpdateHeartFrame(DanmakuSoul soul)
    {
        // 待机固定 frame 0；仅满蓄力切到 frame 2（不再 0/1 闪烁）。
        var frame = Data.ZHold >= ChargeFullHold ? 2 : 0;
        if (frame == Data.LastHeartFrame)
            return;

        var texture = DanmakuYellowSoulAssets.HeartFrame(frame);
        if (texture == null)
            return;

        soul.ApplyExternalSoulTexture(texture);
        Data.LastHeartFrame = frame;
    }

    private static void EnsureChargeFx(DanmakuSoul soul)
    {
        if (Data.ChargeFxRoot != null && GodotObject.IsInstanceValid(Data.ChargeFxRoot))
            return;

        // 残影 / 粒子画在魂心之下；本体 TextureRect 默认 ZIndex=0。
        var root = new Control
        {
            Name = "YellowChargeFx",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = -1,
        };
        soul.Node.AddChildSafely(root);
        Data.ChargeFxRoot = root;

        Data.ChargeGhostA = CreateGhost(root, "ChargeGhostA");
        Data.ChargeGhostB = CreateGhost(root, "ChargeGhostB");

        var chargeTex = DanmakuYellowSoulAssets.ChargeOrb;
        for (var i = 0; i < Data.ChargeOrbs.Length; i++)
        {
            var orb = new TextureRect
            {
                Name = $"ChargeOrb_{i}",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = chargeTex,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Keep,
                Visible = false,
                ZIndex = 1,
            };
            if (chargeTex != null)
            {
                var texSize = chargeTex.GetSize();
                orb.Size = texSize;
                orb.PivotOffset = texSize * 0.5f;
            }

            root.AddChildSafely(orb);
            Data.ChargeOrbs[i] = orb;
        }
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
        };
        root.AddChildSafely(ghost);
        return ghost;
    }

    private static void UpdateChargeFx(DanmakuSoul soul)
    {
        if (Data.ChargeFxRoot == null || !GodotObject.IsInstanceValid(Data.ChargeFxRoot))
            return;

        var zHoldDr = ZHoldDr;
        UpdateChargeGhosts(zHoldDr);
        UpdateChargeOrbs(zHoldDr);
    }

    /// <summary>
    /// ① 外圈黄魂残影：frame 0 双层同心放大（用 <see cref="Control.Scale"/>，避免 Keep 模式下 Size 放大不拉伸导致偏左上）。
    /// </summary>
    private static void UpdateChargeGhosts(float zHoldDr)
    {
        var nolimit = zHoldDr - 35f;
        if (nolimit < 0f)
        {
            HideChargeGhosts();
            return;
        }

        var yellow = DanmakuYellowSoulAssets.HeartFrame(0);
        if (yellow == null)
        {
            HideChargeGhosts();
            return;
        }

        var pivot = DanmakuSoul.HitboxSize * 0.5f;
        var waveA = Mathf.Abs(Mathf.Sin(nolimit / 10f));
        var waveB = Mathf.Abs(Mathf.Sin(nolimit / 14f));
        PlaceGhostCentered(Data.ChargeGhostA, yellow, pivot, 1.05f + waveA);
        PlaceGhostCentered(Data.ChargeGhostB, yellow, pivot, 1.25f + waveB);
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
        // Position 是未缩放控件的左上角；绕 PivotOffset 放大后视觉中心仍在 pivot。
        ghost.Position = pivot - texSize * 0.5f;
        ghost.Rotation = Data.Presentation ? Data.Aim.Angle() : 0f;
        ghost.Modulate = new Color(1f, 1f, 1f, GhostAlpha);
        ghost.Visible = true;
    }

    /// <summary>
    /// ② 环绕充能粒子；满蓄（DR <c>z_hold &gt;= 40</c>）后立即隐藏。
    /// </summary>
    private static void UpdateChargeOrbs(float zHoldDr)
    {
        if (zHoldDr < 15f || zHoldDr >= 40f)
        {
            HideChargeOrbs();
            return;
        }

        var chargeTex = DanmakuYellowSoulAssets.ChargeOrb;
        if (chargeTex == null)
        {
            HideChargeOrbs();
            return;
        }

        var zCharge = Mathf.Min(zHoldDr - 15f, 35f);
        var alpha = Mathf.Clamp(zCharge / 5f, 0f, 1f);
        var gmScale = 4f - ((zCharge * 2f) / 35f);
        var displayScale = gmScale / ChargeSpriteBakeScale;
        var radius = 35f - zCharge;
        var pivot = DanmakuSoul.HitboxSize * 0.5f;
        var texSize = chargeTex.GetSize();

        for (var i = 0; i < Data.ChargeOrbs.Length; i++)
        {
            var orb = Data.ChargeOrbs[i];
            if (orb == null || !GodotObject.IsInstanceValid(orb))
                continue;

            var rot = (i * 90f) + (zCharge * 5f);
            var rad = Mathf.DegToRad(rot);
            var orbit = pivot + new Vector2(Mathf.Sin(rad), Mathf.Cos(rad)) * radius;
            orb.Texture = chargeTex;
            orb.Size = texSize;
            orb.PivotOffset = texSize * 0.5f;
            orb.Scale = Vector2.One * displayScale;
            orb.Position = orbit - texSize * 0.5f;
            orb.Modulate = new Color(1f, 1f, 1f, alpha);
            orb.Visible = true;
        }
    }

    private static void HideChargeGhosts()
    {
        if (Data.ChargeGhostA != null && GodotObject.IsInstanceValid(Data.ChargeGhostA))
        {
            Data.ChargeGhostA.Visible = false;
            Data.ChargeGhostA.Scale = Vector2.One;
        }

        if (Data.ChargeGhostB != null && GodotObject.IsInstanceValid(Data.ChargeGhostB))
        {
            Data.ChargeGhostB.Visible = false;
            Data.ChargeGhostB.Scale = Vector2.One;
        }
    }

    private static void HideChargeOrbs()
    {
        foreach (var orb in Data.ChargeOrbs)
        {
            if (orb == null || !GodotObject.IsInstanceValid(orb))
                continue;

            orb.Visible = false;
            orb.Scale = Vector2.One;
        }
    }

    private static void HideChargeVisuals()
    {
        HideChargeGhosts();
        HideChargeOrbs();
    }

    private static void ClearChargeFx()
    {
        HideChargeVisuals();

        if (Data.ChargeFxRoot != null && GodotObject.IsInstanceValid(Data.ChargeFxRoot))
            Data.ChargeFxRoot.QueueFree();

        Data.ChargeFxRoot = null;
        Array.Clear(Data.ChargeOrbs);
        Data.ChargeGhostA = null;
        Data.ChargeGhostB = null;
    }

    private static void BeginChargeLoop() => DanmakuYellowSoulSounds.BeginChargeBed(0.1f);

    /// <summary>满蓄后若一直按着，底噪继续循环，直到松开或打出大招。</summary>
    private static void TickChargeLoopAudio(float delta)
    {
        var span = Mathf.Max(ChargeFullHold - ChargeStartHold, 1f);
        var pitch = Data.ZHold >= ChargeFullHold
            ? 1f
            : Mathf.Clamp(0.1f + ((Data.ZHold - ChargeStartHold) / span) * 0.9f, 0.1f, 1f);
        DanmakuYellowSoulSounds.TickChargeBed(delta, pitch);
    }

    private static void StopChargeLoop() => DanmakuYellowSoulSounds.StopChargeBed();
}
