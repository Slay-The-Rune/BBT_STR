using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=42</c> 追踪。Seth 的 SupportFire：准星从框外漂进来，追灵魂最近 5 次预测点的平均，蓄力后爆炸。
/// 可擦，不造成伤害，碰到也不消失。爆炸重叠时 d=0 给 3 层虚弱，d≥1 给 4 层脆弱。
/// 原作 90 帧的回合只来得及炸一次。这里把同一套循环铺满红宝石回合，所以会再炸。
/// 两只眼睛同时追，第二只从更高处晚约一秒出现，锁定不会叠在同一拍。
/// </summary>
internal static class DanmakuRubyRaiderTrackPattern
{
    internal const int PatternId = 42;

    private const float DrBoxPx = DanmakuKnightToothBullet.DrBoxPx;

    /// <summary>子弹阶段第 12 帧才生成准星。</summary>
    private const float SpawnDelaySeconds = 12f / 30f;

    /// <summary>第二只眼睛晚这一拍再进，避免两只锁在同一帧。</summary>
    private const float SecondEyeDelaySeconds = 1f;

    /// <summary>第二只从框心往上偏这么多，进场时和第一只错开。</summary>
    private const float SecondEyeYOffsetFraction = -0.28f;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet)
    {
        _ = damagePerBullet;
        return RunAsync(enemy, stacks: 3, weak: true);
    }

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet)
    {
        _ = damagePerBullet;
        return RunAsync(enemy, stacks: 4, weak: false);
    }

    private static Task RunAsync(MonsterModel enemy, int stacks, bool weak) =>
        DanmakuRubyRaiderSession.Run(enemy, async (arena, field, bounds) =>
        {
            _ = arena;
            _ = TaskHelper.RunSafely(CreatureCmd.TriggerAnim(enemy.Creature, "Attack", 0.8f));
            if (!await DanmakuRubyRaiderSession.Wait(enemy, field, SpawnDelaySeconds))
                return;

            var scale = bounds.Size.Y / DrBoxPx;
            var aim = DanmakuRubyRaiderAimBullet.Create(bounds, scale, stacks, weak);
            if (field.SpawnAt(aim, enemy, "ruby.track.aim", 0) == null)
                return;

            if (!await DanmakuRubyRaiderSession.Wait(enemy, field, SecondEyeDelaySeconds))
                return;

            var second = DanmakuRubyRaiderAimBullet.Create(
                bounds,
                scale,
                stacks,
                weak,
                bounds.Size.Y * SecondEyeYOffsetFraction);
            if (field.SpawnAt(second, enemy, "ruby.track.aim", 1) == null)
                return;

            var remain = DanmakuRubyRaiderPace.PatternSeconds - SpawnDelaySeconds - SecondEyeDelaySeconds;
            if (remain > 0f)
                await DanmakuRubyRaiderSession.Wait(enemy, field, remain);
        });
}
