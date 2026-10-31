using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=41</c> 射击！外圈、内圈和四道刻度跟灵魂 1.5 秒，急变向会甩偏甚至抖，红得越来越深，然后出箭。
/// 箭用提亮后的弩手原版 <c>arrow</c>（<c>ruby_raider_bolt.png</c>），尖插在框上，可消可擦，不因插上而消失，跨回合仍留。d=0 两轮，d≥1 三轮。
/// </summary>
internal static class DanmakuRubyRaiderFirePattern
{
    internal const int PatternId = 41;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(
            enemy,
            damagePerBullet,
            rounds: 2,
            gapSeconds: DanmakuRubyRaiderPace.FireGapD0Seconds,
            tailSeconds: DanmakuRubyRaiderPace.FireTailD0Seconds);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(
            enemy,
            damagePerBullet,
            rounds: 3,
            gapSeconds: DanmakuRubyRaiderPace.FireGapD1Seconds,
            tailSeconds: DanmakuRubyRaiderPace.FireTailD1Seconds);

    private static Task RunAsync(
        MonsterModel enemy,
        int damagePerBullet,
        int rounds,
        float gapSeconds,
        float tailSeconds) =>
        DanmakuRubyRaiderSession.Run(enemy, async (arena, field, bounds) =>
        {
            for (var round = 0; round < rounds; round++)
            {
                if (!DanmakuRubyRaiderSession.Alive(enemy, field))
                    return;

                var aim = DanmakuRubyRaiderAim.TryCreate(arena.Interior);
                var elapsed = 0f;
                var stuckAt = DanmakuRubyRaiderSession.TrySoulCenter(arena) ?? bounds.GetCenter();
                try
                {
                    while (elapsed < DanmakuRubyRaiderPace.FireAimSeconds)
                    {
                        await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                        if (!DanmakuRubyRaiderSession.Alive(enemy, field))
                            return;

                        var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                        elapsed += dt;
                        var soul = DanmakuRubyRaiderSession.TrySoulCenter(arena) ?? stuckAt;
                        stuckAt = soul;
                        aim?.Tick(soul, dt, Mathf.Clamp(elapsed / DanmakuRubyRaiderPace.FireAimSeconds, 0f, 1f));
                    }
                }
                finally
                {
                    aim?.Dispose();
                }

                if (!DanmakuRubyRaiderSession.Alive(enemy, field))
                    return;

                var point = aim?.Point ?? stuckAt;
                var stick = new Vector2(
                    Mathf.Clamp(point.X, bounds.Position.X + 12f, bounds.Position.X + bounds.Size.X - 12f),
                    Mathf.Clamp(point.Y, bounds.Position.Y + 12f, bounds.Position.Y + bounds.Size.Y - 12f));
                var from = DanmakuRubyRaiderAnchors.TryCenterField(enemy)
                    ?? new Vector2(bounds.Position.X + bounds.Size.X + 48f, stick.Y);
                TaskHelper.RunSafely(CreatureCmd.TriggerAnim(enemy.Creature, "Attack", 0.1f));
                DanmakuCombatSounds.PlayChargeShotFire();
                var bolt = DanmakuRubyRaiderBullets.CreateBolt(from, stick, damagePerBullet);
                if (field.Spawn(bolt, enemy) == null)
                    return;

                if (!await DanmakuRubyRaiderSession.WaitWhile(
                        enemy,
                        field,
                        () => field.AnyUnconsumed(bullet =>
                            ReferenceEquals(bullet, bolt) && bullet.RubyRaiderRuntime is { Stuck: false }),
                        0.85f))
                    return;

                if (round + 1 < rounds && !await DanmakuRubyRaiderSession.Wait(enemy, field, gapSeconds))
                    return;
            }

            if (tailSeconds > 0f)
                await DanmakuRubyRaiderSession.Wait(enemy, field, tailSeconds);
        });
}
