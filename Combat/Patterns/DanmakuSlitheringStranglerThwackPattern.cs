using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=45</c> <c>d=0</c> 重击。红蛇皮双藤贴着灵魂高度水平射出，没有仰俯。
/// 预警到发射约 0.5 秒。一共四发，每发单独预警，上一发离场后再发下一发。
/// 规格 tip <c>3769a39b741a317559859b104e7100a2eeb189e7</c> 只写了一侧水平藤；
/// 实测单发色块被判敷衍，这里改成四发可读的双藤。
/// </summary>
internal static class DanmakuSlitheringStranglerThwackPattern
{
    internal const int PatternId = 45;

    /// <summary>预警出现到弹体射出的间隔。</summary>
    internal const float WarningToShotSeconds = 0.5f;

    internal const int ShotCount = 4;

    /// <summary>上一发离开框之后，再空一拍才出下一发的预警。</summary>
    private const float BetweenShotsSeconds = 0.38f;

    internal static async Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        field.BeginSimulation(enemy, arena.LocalSoul);

        try
        {
            DanmakuSlitheringStrangler.PlayAttack(enemy, "Attack");
            var anchor = DanmakuRubyRaiderAnchors.TryCenterField(enemy);
            var fromRight = anchor is { } at && at.X > bounds.GetCenter().X;
            var damage = Math.Max(0, damagePerBullet);
            for (var shot = 0; shot < ShotCount; shot++)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!IsFieldActive(field) || enemy.Creature.IsDead)
                    return;

                var right = shot % 2 == 0 ? fromRight : !fromRight;
                if (!await FireOneAsync(field, bounds, enemy, damage, right))
                    return;

                if (shot + 1 < ShotCount)
                    await WaitSecondsAsync(field, BetweenShotsSeconds);
            }
        }
        finally
        {
            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    private static async Task<bool> FireOneAsync(
        DanmakuBulletField field,
        Rect2 bounds,
        MonsterModel enemy,
        int damage,
        bool fromRight)
    {
        var size = DanmakuSlitheringStranglerBullets.ThwackSize;
        var y = LockedSoulY(bounds, size.Y * 0.5f);
        await DanmakuTrajectoryWarning.PlayInArenaAsync(
            DanmakuTrajectoryWarning.HorizontalLine(y, bounds, WarningToShotSeconds));

        await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
        if (!IsFieldActive(field) || enemy.Creature.IsDead)
            return false;

        var topLeft = new Vector2(
            fromRight ? bounds.End.X + 6f : bounds.Position.X - size.X - 6f,
            y - size.Y * 0.5f);
        var speed = Math.Max(1f, bounds.Size.X) / DanmakuSlitheringStranglerBullets.ThwackCrossSeconds;
        var velocity = new Vector2(fromRight ? -speed : speed, 0f);
        DanmakuCombatSounds.PlayWideSlashLow(0.7f);
        var shot = DanmakuSlitheringStranglerBullets.CreateThwack(topLeft, velocity, damage);
        if (field.Spawn(shot, enemy) == null)
            return false;

        var clear = DanmakuSlitheringStranglerBullets.ThwackCrossSeconds
            * (1f + size.X / Math.Max(1f, bounds.Size.X))
            + 0.22f;
        await WaitUntilGoneAsync(field, shot, clear);
        return IsFieldActive(field);
    }

    private static float LockedSoulY(Rect2 bounds, float halfHeight)
    {
        var soul = DanmakuArenaHost.Arena?.LocalSoul;
        var y = soul != null && GodotObject.IsInstanceValid(soul.Node)
            ? soul.GetTrailSampleCenter().Y
            : bounds.GetCenter().Y;
        var min = bounds.Position.Y + halfHeight;
        var max = bounds.End.Y - halfHeight;
        if (max < min)
            return bounds.GetCenter().Y;

        return Mathf.Clamp(y, min, max);
    }

    private static async Task WaitSecondsAsync(DanmakuBulletField field, float seconds)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field))
                return;

            elapsed += await DanmakuFrameWait.NextDeltaAsync();
        }
    }

    private static async Task WaitUntilGoneAsync(DanmakuBulletField field, DanmakuBullet shot, float timeout)
    {
        var elapsed = 0f;
        while (elapsed < timeout)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field))
                return;

            if (!field.AnyUnconsumed(bullet => ReferenceEquals(bullet, shot)))
                return;

            elapsed += await DanmakuFrameWait.NextDeltaAsync();
        }
    }

    private static bool IsFieldActive(DanmakuBulletField field)
    {
        if (DanmakuArenaHost.Arena?.BulletField != field)
            return false;

        var node = field.Node;
        return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
    }
}
