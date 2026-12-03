using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Cards;

namespace BBT_STR.Combat;

/// <summary>竖缝喷弹：沿缝排开后左右飞，外观用墨影幻灵墨点。</summary>
internal static class DanmakuKnightToothBullet
{
    internal const string TypeId = "knight_tooth";

    internal const float GrazePoints = DanmakuVantomInkDotBullet.GrazePoints;

    internal const float FadeOutSeconds = 10f / 30f;

    internal const int Count = 13;

    internal const float RangeDrPx = 144f;

    internal const float DrBoxPx = 170f;

    /// <summary>DR 慢弹 2px/帧，STS2 框更大，提到 5 才看得出喷出。</summary>
    internal const float SlowTopPxPerFrame = 2.9f;

    internal const float FastTopPxPerFrame = 5.7f;

    /// <summary>DR 负 friction：慢 -0.05、快 -0.2（px/帧²）。</summary>
    internal const float SlowAccelPxPerFrame2 = 0.075f;

    internal const float FastAccelPxPerFrame2 = 0.3f;

    private const float AimSpriteUpOffsetRadians = Mathf.Pi * 0.5f;

    internal static DanmakuBullet Create(
        Vector2 center,
        bool goLeft,
        bool fast,
        float scale,
        float topJitterPxPerFrame,
        int damage,
        bool homeAfterExit = false,
        bool waitForAllExit = false,
        DanmakuSoul? lockedSoul = null,
        Vector2? sprayDirection = null,
        Rect2? exitBounds = null,
        bool previewWound = true,
        bool useSplitterArt = false)
    {
        var visual = useSplitterArt ? new Vector2(35f, 24f) : DanmakuVantomInkDotBullet.VisualSize;
        var dir = sprayDirection ?? (goLeft ? Vector2.Left : Vector2.Right);
        var topFrame = (fast ? FastTopPxPerFrame : SlowTopPxPerFrame) + topJitterPxPerFrame;
        var accelFrame = fast ? FastAccelPxPerFrame2 : SlowAccelPxPerFrame2;
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = center - visual * 0.5f,
            Velocity = Vector2.Zero,
            VisualSize = visual,
            HitboxSize = visual * DanmakuVantomInkDotBullet.HitboxScale,
            TexturePath = useSplitterArt ? DanmakuBoxSplitterAssets.ToothTexturePath : DanmakuBulletAssets.VantomAtlas,
            GrazePoints = GrazePoints,
            // 斜切齿弹命中后继续飞行；慢端仍会完整生成这轮放射弹。
            Indestructible = useSplitterArt,
            Damage = damage,
            OutOfBoundsFadeSeconds = homeAfterExit ? null : FadeOutSeconds,
            RotationRadians = dir.Angle() + AimSpriteUpOffsetRadians,
            KnightToothRuntime = new DanmakuKnightToothRuntime
            {
                GoLeft = goLeft,
                TopSpeedPxPerSec = topFrame * 30f * scale,
                AccelPxPerSec2 = accelFrame * 30f * 30f * scale,
                Center = center,
                HomeAfterExit = homeAfterExit,
                WaitForAllExit = waitForAllExit,
                LockedSoul = lockedSoul,
                LastAimRadians = dir.Angle() + AimSpriteUpOffsetRadians,
                SprayDir = dir,
                ExitBounds = exitBounds,
                PreviewWound = previewWound,
                UseSplitterArt = useSplitterArt,
            },
        };
    }

    internal static DanmakuBullet CreateSeamHit(Rect2 rect, int damage) => new()
    {
        TypeId = TypeId,
        Position = rect.Position,
        Velocity = Vector2.Zero,
        VisualSize = rect.Size,
        HitboxSize = rect.Size,
        TexturePath = string.Empty,
        Damage = damage,
        Indestructible = true,
        KnightToothRuntime = new DanmakuKnightToothRuntime
        {
            Center = rect.GetCenter(),
            Active = true,
            SeamHit = true,
        },
    };

    internal static DanmakuBullet CreateRadial(
        Vector2 center,
        float angleRadians,
        bool fast,
        float scale,
        float topJitterPxPerFrame,
        int damage)
    {
        var dir = Vector2.FromAngle(angleRadians);
        return Create(center, dir.X < 0f, fast, scale, topJitterPxPerFrame, damage,
            sprayDirection: dir, previewWound: false, useSplitterArt: true);
    }

    /// <summary>肢解受击：弃牌堆 +1 伤口（斩击与墨点共用）。</summary>
    internal static void GiveWoundOnHit(Creature target, bool preview = true) =>
        TaskHelper.RunSafely(ApplyWoundAsync(target, preview));

    internal static async Task ApplyWoundAsync(Creature target, bool preview = true)
    {
        if (target.IsDead)
            return;
        if (preview)
            await CardPileCmd.AddToCombatAndPreview<Wound>(target, PileType.Discard, 1, null);
        else if ((target.Player ?? target.PetOwner) is { } player && target.CombatState is { } combat)
            await CardPileCmd.AddGeneratedCardToCombat(combat.CreateCard<Wound>(player), PileType.Discard, null);
    }

    internal static void Activate(DanmakuBullet bullet)
    {
        if (bullet.KnightToothRuntime is not { } rt)
            return;

        rt.Launched = true;
        rt.Active = true;
    }

    internal static void DisableContact(DanmakuBullet bullet)
    {
        if (bullet.KnightToothRuntime is { } runtime)
            runtime.Active = false;
    }

    internal static bool IsActive(DanmakuBullet bullet) =>
        bullet.TypeId == TypeId && bullet.KnightToothRuntime is { Active: true };

    internal static bool CanDamage(DanmakuBullet bullet) =>
        IsActive(bullet) && bullet.Damage > 0 && !bullet.Consumed;

    internal static bool CanGraze(DanmakuBullet bullet) =>
        IsActive(bullet) && bullet.GrazePoints > 0f && !bullet.Consumed;

    internal static void TickMotion(DanmakuBullet bullet, float delta)
    {
        var rt = bullet.KnightToothRuntime;
        if (rt == null || rt.SeamHit)
            return;
        rt.ArtAge += delta;

        switch (rt.Phase)
        {
            case DanmakuKnightToothPhase.HoldOutside:
                TickHoldOutside(bullet, rt, delta);
                return;
            case DanmakuKnightToothPhase.Aim:
                TickAim(bullet, rt, delta);
                return;
            case DanmakuKnightToothPhase.Home:
                TickHome(bullet, rt, delta);
                return;
            default:
                TickSpray(bullet, rt, delta);
                return;
        }
    }

    internal static bool IsStillSpraying(DanmakuBullet bullet) =>
        bullet.TypeId == TypeId
        && !bullet.Consumed
        && bullet.KnightToothRuntime is { Phase: DanmakuKnightToothPhase.Spray };

    internal static void ReleaseAim(DanmakuBullet bullet)
    {
        if (bullet.Consumed || bullet.KnightToothRuntime is not { } rt)
            return;

        if (rt.Phase is DanmakuKnightToothPhase.Aim or DanmakuKnightToothPhase.Home)
            return;

        rt.Phase = DanmakuKnightToothPhase.Aim;
        rt.PhaseElapsed = 0f;
        rt.Rest = rt.Center;
        rt.CurrentSpeedPxPerSec = 0f;
    }

    internal static bool TickLifetime(DanmakuBullet bullet, Rect2 playableBounds, float delta)
    {
        var rt = bullet.KnightToothRuntime;
        if (rt?.SeamHit == true)
            return false;

        playableBounds = rt?.ExitBounds ?? playableBounds;
        if (rt is { HomeAfterExit: true })
            return TickHomingLifetime(bullet, rt, playableBounds);

        return DanmakuBulletOutOfBoundsLifetime.Tick(bullet, playableBounds, delta);
    }

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        var size = bullet.HitboxSize;
        var origin = bullet.KnightToothRuntime?.Center ?? (bullet.Position + bullet.VisualSize * 0.5f);
        return new Rect2(origin - size * 0.5f, size);
    }

    internal static Control CreateVisual(DanmakuBullet data)
    {
        if (data.KnightToothRuntime?.SeamHit == true)
            return new Control { MouseFilter = Control.MouseFilterEnum.Ignore };

        if (data.KnightToothRuntime?.UseSplitterArt == true)
        {
            var tooth = new TextureRect
            {
                Name = "SplitterTooth",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                Size = data.VisualSize,
                PivotOffset = data.VisualSize * 0.5f,
            };
            DanmakuBoxSplitterAssets.ApplyNearest(tooth);
            SyncVisual(tooth, data);
            return tooth;
        }

        var node = DanmakuVantomInkDotBullet.CreateVisual(data);
        node.Name = $"Bullet_{TypeId}";
        return node;
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        if (data.KnightToothRuntime?.SeamHit == true)
            return;

        if (data.KnightToothRuntime is { UseSplitterArt: true } runtime && node is TextureRect tooth)
        {
            tooth.Texture = DanmakuBoxSplitterAssets.Tooth(runtime.ArtAge >= 0.22f);
            tooth.Position = data.Position;
            tooth.Rotation = data.RotationRadians - AimSpriteUpOffsetRadians;
            tooth.Modulate = Colors.White with { A = DanmakuBulletOutOfBoundsLifetime.GetAlpha(data) };
            return;
        }

        DanmakuVantomInkDotBullet.SyncVisual(node, data);
        node.Modulate = Colors.White with { A = DanmakuBulletOutOfBoundsLifetime.GetAlpha(data) };
        node.Visible = true;
    }

    private static void TickSpray(DanmakuBullet bullet, DanmakuKnightToothRuntime rt, float delta)
    {
        var dir = ResolveSprayDir(rt);
        bullet.RotationRadians = dir.Angle() + AimSpriteUpOffsetRadians;
        rt.LastAimRadians = bullet.RotationRadians;
        if (!rt.Launched)
        {
            bullet.Position = rt.Center - bullet.VisualSize * 0.5f;
            return;
        }

        if (rt.SpeedMult < 1f)
        {
            rt.SpeedMult = Mathf.Min(1f, rt.SpeedMult + delta * 6f);
            rt.CurrentSpeedPxPerSec = rt.TopSpeedPxPerSec * rt.SpeedMult;
        }
        else
            rt.CurrentSpeedPxPerSec += rt.AccelPxPerSec2 * delta;

        rt.Center += dir * rt.CurrentSpeedPxPerSec * delta;
        bullet.Position = rt.Center - bullet.VisualSize * 0.5f;
    }

    private static void TickHoldOutside(DanmakuBullet bullet, DanmakuKnightToothRuntime rt, float delta)
    {
        rt.PhaseElapsed += delta;
        var bob = Mathf.Sin(rt.PhaseElapsed * 8.2f) * 1.2f;
        var center = rt.Rest + new Vector2(0f, bob);
        var dir = ResolveSprayDir(rt);
        ApplyPose(bullet, rt, center, dir, delta);
    }

    private static void TickAim(DanmakuBullet bullet, DanmakuKnightToothRuntime rt, float delta)
    {
        UpdateLaggedSoul(rt, delta);
        rt.PhaseElapsed += delta;
        var bob = Mathf.Sin(rt.PhaseElapsed * 8.2f) * 1.5f;
        var center = rt.Rest + new Vector2(0f, bob);
        var toLagged = rt.LastSoulCenter - center;
        var fallback = rt.GoLeft ? Vector2.Left : Vector2.Right;
        var aimDir = toLagged.LengthSquared() < 16f ? fallback : toLagged;
        ApplyPose(bullet, rt, center, aimDir, delta);
        if (rt.PhaseElapsed < DanmakuVantomInkDotBullet.TrailAimSeconds)
            return;

        rt.HomeDir = aimDir.Normalized();
        rt.Rest = center;
        rt.Phase = DanmakuKnightToothPhase.Home;
        rt.PhaseElapsed = 0f;
    }

    private static void TickHome(DanmakuBullet bullet, DanmakuKnightToothRuntime rt, float delta)
    {
        rt.PhaseElapsed += delta;
        var t = rt.PhaseElapsed;
        var travel = DanmakuVantomInkDotBullet.TrailHomeInitialSpeed * t
            + DanmakuVantomInkDotBullet.TrailHomeCubicAccel * t * t * t;
        var center = rt.Rest + rt.HomeDir * travel;
        ApplyPose(bullet, rt, center, rt.HomeDir, delta);
    }

    private static bool TickHomingLifetime(
        DanmakuBullet bullet,
        DanmakuKnightToothRuntime rt,
        Rect2 playableBounds)
    {
        if (rt.Phase == DanmakuKnightToothPhase.Spray)
        {
            if (!rt.Launched || !DanmakuBulletOutOfBoundsLifetime.IsOutsidePlayableBounds(bullet, playableBounds))
                return false;

            rt.Phase = rt.WaitForAllExit
                ? DanmakuKnightToothPhase.HoldOutside
                : DanmakuKnightToothPhase.Aim;
            rt.PhaseElapsed = 0f;
            rt.Rest = rt.Center;
            rt.CurrentSpeedPxPerSec = 0f;
            return false;
        }

        if (rt.Phase is DanmakuKnightToothPhase.HoldOutside or DanmakuKnightToothPhase.Aim)
            return false;

        var center = bullet.Position + bullet.VisualSize * 0.5f;
        const float margin = 120f;
        var grown = new Rect2(
            playableBounds.Position - new Vector2(margin, margin),
            playableBounds.Size + new Vector2(margin * 2f, margin * 2f));
        return rt.PhaseElapsed > 4.2f || !grown.HasPoint(center);
    }

    private static void ApplyPose(
        DanmakuBullet bullet,
        DanmakuKnightToothRuntime rt,
        Vector2 center,
        Vector2 dir,
        float delta)
    {
        rt.Center = center;
        bullet.Position = center - bullet.VisualSize * 0.5f;
        if (dir.LengthSquared() < 0.0001f)
        {
            bullet.RotationRadians = rt.LastAimRadians;
            return;
        }

        var target = dir.Angle() + AimSpriteUpOffsetRadians;
        var blend = delta <= 0f ? 0f : 1f - Mathf.Exp(-delta / DanmakuVantomInkDotBullet.TrailTurnLagSeconds);
        rt.LastAimRadians = Mathf.LerpAngle(rt.LastAimRadians, target, blend);
        bullet.RotationRadians = rt.LastAimRadians;
    }

    private static void UpdateLaggedSoul(DanmakuKnightToothRuntime rt, float delta)
    {
        var sample = rt.LastSoulCenter;
        var soul = rt.LockedSoul;
        if (soul != null && GodotObject.IsInstanceValid(soul.Node) && soul.ParticipatesInDanmaku)
            sample = soul.GetHitbox().GetCenter();

        if (!rt.LagReady)
        {
            rt.LastSoulCenter = sample;
            rt.LagReady = true;
            return;
        }

        var blend = 1f - Mathf.Exp(-delta / DanmakuVantomInkDotBullet.TrailSoulLagSeconds);
        rt.LastSoulCenter = rt.LastSoulCenter.Lerp(sample, blend);
    }

    private static Vector2 ResolveSprayDir(DanmakuKnightToothRuntime rt) =>
        rt.SprayDir.LengthSquared() < 0.0001f
            ? (rt.GoLeft ? Vector2.Left : Vector2.Right)
            : rt.SprayDir.Normalized();
}

internal sealed class DanmakuKnightToothRuntime
{
    internal Rect2? ExitBounds;

    internal bool SeamHit;
    internal bool PreviewWound = true;
    internal bool UseSplitterArt;
    internal float ArtAge;

    internal bool Active;

    internal bool Launched;

    internal bool GoLeft;

    internal float TopSpeedPxPerSec;

    internal float AccelPxPerSec2;

    internal float SpeedMult;

    internal float CurrentSpeedPxPerSec;

    internal Vector2 Center;

    internal Vector2 SprayDir;

    internal bool HomeAfterExit;

    internal bool WaitForAllExit;

    internal DanmakuSoul? LockedSoul;

    internal DanmakuKnightToothPhase Phase;

    internal Vector2 Rest;

    internal float PhaseElapsed;

    internal Vector2 LastSoulCenter;

    internal float LastAimRadians;

    internal Vector2 HomeDir;

    internal bool LagReady;
}

internal enum DanmakuKnightToothPhase
{
    Spray,
    HoldOutside,
    Aim,
    Home,
}
