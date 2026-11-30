using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Cards;

namespace BBT_STR.Combat;

/// <summary>沿斩缝排开并向两侧飞散，外观用墨影幻灵墨点。</summary>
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
        Vector2 direction,
        bool fast,
        float scale,
        float topJitterPxPerFrame,
        int damage)
    {
        var visual = DanmakuVantomInkDotBullet.VisualSize;
        var topFrame = (fast ? FastTopPxPerFrame : SlowTopPxPerFrame) + topJitterPxPerFrame;
        var accelFrame = fast ? FastAccelPxPerFrame2 : SlowAccelPxPerFrame2;
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = center - visual * 0.5f,
            Velocity = Vector2.Zero,
            VisualSize = visual,
            HitboxSize = visual * DanmakuVantomInkDotBullet.HitboxScale,
            TexturePath = DanmakuBulletAssets.VantomAtlas,
            GrazePoints = GrazePoints,
            Indestructible = false,
            Damage = damage,
            OutOfBoundsFadeSeconds = FadeOutSeconds,
            RotationRadians = direction.Angle() + AimSpriteUpOffsetRadians,
            KnightToothRuntime = new DanmakuKnightToothRuntime
            {
                TopSpeedPxPerSec = topFrame * 30f * scale,
                AccelPxPerSec2 = accelFrame * 30f * 30f * scale,
                Center = center,
                Direction = direction,
            },
        };
    }

    /// <summary>肢解受击：弃牌堆 +3 伤口（斩击和墨点共用）。</summary>
    internal static void GiveWoundOnHit(Creature target) => TaskHelper.RunSafely(ApplyWoundAsync(target));

    internal static Task ApplyWoundAsync(Creature target) => target.IsDead
        ? Task.CompletedTask
        : CardPileCmd.AddToCombatAndPreview<Wound>(target, PileType.Discard, 3, null);

    internal static void Activate(DanmakuBullet bullet)
    {
        if (bullet.KnightToothRuntime is not { } rt)
            return;

        rt.Active = true;
    }

    internal static bool IsActive(DanmakuBullet bullet) =>
        bullet.TypeId == TypeId && bullet.KnightToothRuntime is { Active: true };

    internal static bool CanDamage(DanmakuBullet bullet) =>
        IsActive(bullet) && bullet.Damage > 0 && !bullet.Consumed;

    internal static bool CanGraze(DanmakuBullet bullet) =>
        IsActive(bullet) && bullet.GrazePoints > 0f && !bullet.Consumed;

    internal static void TickMotion(DanmakuBullet bullet, float delta)
    {
        if (bullet.KnightToothRuntime is not { Active: true } rt)
            return;

        if (rt.SpeedMult < 1f)
        {
            rt.SpeedMult = Mathf.Min(1f, rt.SpeedMult + delta * 6f);
            rt.CurrentSpeedPxPerSec = rt.TopSpeedPxPerSec * rt.SpeedMult;
        }
        else
            rt.CurrentSpeedPxPerSec += rt.AccelPxPerSec2 * delta;

        rt.Center += rt.Direction * rt.CurrentSpeedPxPerSec * delta;
        bullet.Position = rt.Center - bullet.VisualSize * 0.5f;
    }

    internal static bool TickLifetime(DanmakuBullet bullet, Rect2 playableBounds, float delta) =>
        DanmakuBulletOutOfBoundsLifetime.Tick(bullet, playableBounds, delta);

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        var size = bullet.HitboxSize;
        var origin = bullet.KnightToothRuntime?.Center ?? (bullet.Position + bullet.VisualSize * 0.5f);
        return new Rect2(origin - size * 0.5f, size);
    }

    internal static Control CreateVisual(DanmakuBullet data)
    {
        var node = DanmakuVantomInkDotBullet.CreateVisual(data);
        node.Name = $"Bullet_{TypeId}";
        return node;
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        DanmakuVantomInkDotBullet.SyncVisual(node, data);
        node.Modulate = Colors.White with { A = DanmakuBulletOutOfBoundsLifetime.GetAlpha(data) };
        node.Visible = true;
    }
}

internal sealed class DanmakuKnightToothRuntime
{
    internal bool Active;
    internal float TopSpeedPxPerSec;
    internal float AccelPxPerSec2;
    internal float SpeedMult;
    internal float CurrentSpeedPxPerSec;
    internal Vector2 Center;
    internal Vector2 Direction;
}
