using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=45</c> <c>d=0</c> 重击。同时从左框边和右框边各钉一根活塞藤：
/// 先压成弹簧发抖预警 0.5 秒，然后一下弹出去，再带回弹收回边里（见 <see cref="DanmakuSlitheringStranglerPiston"/>）。
/// 一根锁在灵魂当前高度，另一根错开一条缝，两条横带之间站得下。高度在这一组出现那一刻锁定，不跟灵魂。
/// 这样一组左右一对，一共 5 组、10 根。上一组收回后再出下一组。
/// </summary>
internal static class DanmakuSlitheringStranglerThwackPattern
{
    internal const int PatternId = 45;

    internal const int GroupCount = 5;

    /// <summary>两根的高度至少差这么多，中间留一条能站住的缝。</summary>
    private const float LaneGapPx = 110f;

    /// <summary>上一组缩回边里之后，再空这么久才钉下一组。</summary>
    private const float BetweenGroupsSeconds = 0.28f;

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
            var damage = Math.Max(0, damagePerBullet);
            var margin = DanmakuSlitheringStranglerPiston.HitHalfHeight + 6f;
            var rng = DanmakuPatternRandom.Create("strangler.thwack.lane");
            for (var group = 0; group < GroupCount; group++)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!IsFieldActive(field) || enemy.Creature.IsDead)
                    return;

                var soulY = LockedSoulY(bounds, margin);
                var otherY = OtherLaneY(bounds, soulY, margin);
                var leftOnSoul = rng.Next(2) == 0;
                var left = DanmakuSlitheringStranglerPiston.Create(bounds, fromLeft: true, leftOnSoul ? soulY : otherY, damage);
                var right = DanmakuSlitheringStranglerPiston.Create(bounds, fromLeft: false, leftOnSoul ? otherY : soulY, damage);
                DanmakuCombatSounds.PlayAlert();
                if (field.SpawnAt(left, enemy, "strangler.thwack.left", (uint)group) == null
                    || field.SpawnAt(right, enemy, "strangler.thwack.right", (uint)group) == null)
                    return;

                await WaitUntilGoneAsync(field, left, right, DanmakuSlitheringStranglerPiston.TotalSeconds + 0.5f);
                if (group + 1 < GroupCount)
                    await WaitSecondsAsync(field, BetweenGroupsSeconds);
            }
        }
        finally
        {
            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    /// <summary>另一根尽量放在灵魂高度下方一条缝；底下不够就改到上面。</summary>
    private static float OtherLaneY(Rect2 bounds, float soulY, float margin)
    {
        var min = bounds.Position.Y + margin;
        var max = bounds.End.Y - margin;
        var below = soulY + LaneGapPx;
        if (below <= max)
            return below;

        var above = soulY - LaneGapPx;
        if (above >= min)
            return above;

        return soulY > bounds.GetCenter().Y ? min : max;
    }

    private static float LockedSoulY(Rect2 bounds, float margin)
    {
        var soul = DanmakuSlitheringStrangler.PickChaseSoul();
        var y = soul != null && GodotObject.IsInstanceValid(soul.Node)
            ? soul.GetTrailSampleCenter().Y
            : bounds.GetCenter().Y;
        var min = bounds.Position.Y + margin;
        var max = bounds.End.Y - margin;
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

    private static async Task WaitUntilGoneAsync(
        DanmakuBulletField field,
        DanmakuBullet left,
        DanmakuBullet right,
        float timeout)
    {
        var elapsed = 0f;
        while (elapsed < timeout)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field))
                return;

            if (!field.AnyUnconsumed(bullet => ReferenceEquals(bullet, left) || ReferenceEquals(bullet, right)))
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
