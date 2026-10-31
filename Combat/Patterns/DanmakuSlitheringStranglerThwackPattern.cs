using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=45</c> <c>d=0</c> 重击。贴着灵魂当时的高度拉一条水平预警，0.5 秒后沿这条线射出。
/// 规格 tip <c>3769a39b741a317559859b104e7100a2eeb189e7</c>。
/// 横条宽度和穿过框的时间摘要没写，取一条短而厚的藤条，大约 0.32 秒过框。
/// </summary>
internal static class DanmakuSlitheringStranglerThwackPattern
{
    internal const int PatternId = 45;

    /// <summary>预警出现到弹体射出的间隔。</summary>
    internal const float WarningToShotSeconds = 0.5f;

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
            var y = LockedSoulY(bounds);
            await DanmakuTrajectoryWarning.PlayInArenaAsync(
                DanmakuTrajectoryWarning.HorizontalLine(y, bounds, WarningToShotSeconds));

            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            var anchor = DanmakuRubyRaiderAnchors.TryCenterField(enemy);
            var fromRight = anchor is { } at && at.X > bounds.GetCenter().X;
            var size = DanmakuSlitheringStranglerBullets.ThwackSize;
            var topLeft = new Vector2(
                fromRight ? bounds.End.X + 4f : bounds.Position.X - size.X - 4f,
                Mathf.Clamp(y - size.Y * 0.5f, bounds.Position.Y, Mathf.Max(bounds.Position.Y, bounds.End.Y - size.Y)));
            var speed = bounds.Size.X / DanmakuSlitheringStranglerBullets.ThwackCrossSeconds;
            var velocity = new Vector2(fromRight ? -speed : speed, 0f);
            DanmakuCombatSounds.PlayWideSlashLow(0.72f);
            var shot = DanmakuSlitheringStranglerBullets.CreateThwack(topLeft, velocity, Math.Max(0, damagePerBullet));
            if (field.Spawn(shot, enemy) == null)
                return;

            await WaitUntilGoneAsync(field, shot, DanmakuSlitheringStranglerBullets.ThwackCrossSeconds + 0.45f);
        }
        finally
        {
            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    private static float LockedSoulY(Rect2 bounds)
    {
        var soul = DanmakuArenaHost.Arena?.LocalSoul;
        var y = soul != null && GodotObject.IsInstanceValid(soul.Node)
            ? soul.GetTrailSampleCenter().Y
            : bounds.GetCenter().Y;
        return Mathf.Clamp(y, bounds.Position.Y + 8f, bounds.End.Y - 8f);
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
