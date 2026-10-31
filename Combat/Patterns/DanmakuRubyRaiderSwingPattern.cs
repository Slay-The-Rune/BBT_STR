using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=36</c> 挥舞。小柄白斧 <c>spr_ruby_axe_handled</c> 从敌人方向掷进框，
/// 划开口朝右的 U 后飞出。d=0 三挥，d≥1 四挥且间隔更短，精灵相同。
/// </summary>
internal static class DanmakuRubyRaiderSwingPattern
{
    internal const int PatternId = 36;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, swings: 3, gapSeconds: 0.42f);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, swings: 4, gapSeconds: 0.16f);

    private static Task RunAsync(MonsterModel enemy, int damagePerBullet, int swings, float gapSeconds) =>
        DanmakuRubyRaiderSession.Run(enemy, async (arena, field, bounds) =>
        {
            _ = arena;
            if (!await DanmakuRubyRaiderSession.Wait(enemy, field, 0.12f))
                return;

            var origin = DanmakuRubyRaiderAnchors.TryCenterField(enemy);
            for (var i = 0; i < swings; i++)
            {
                if (!DanmakuRubyRaiderSession.Alive(enemy, field))
                    return;

                TaskHelper.RunSafely(CreatureCmd.TriggerAnim(enemy.Creature, "Attack", 0.12f));
                DanmakuCombatSounds.PlayWideSlashLow();
                var axe = DanmakuRubyRaiderBullets.CreateSwingAxe(BuildUPath(bounds, i, swings, origin), damagePerBullet);
                if (field.Spawn(axe, enemy) == null)
                    return;

                if (!await DanmakuRubyRaiderSession.WaitWhile(
                        enemy,
                        field,
                        () => field.AnyUnconsumed(bullet => ReferenceEquals(bullet, axe)),
                        2.6f))
                    return;

                if (i + 1 < swings && !await DanmakuRubyRaiderSession.Wait(enemy, field, gapSeconds))
                    return;
            }
        });

    /// <summary>开口朝右：从右侧进入，到左侧转弯，再从右侧飞出。</summary>
    private static Vector2[] BuildUPath(Rect2 bounds, int index, int count, Vector2? origin)
    {
        var lane = (index + 1f) / (count + 1f);
        var topY = Mathf.Lerp(bounds.Position.Y + bounds.Size.Y * 0.16f, bounds.Position.Y + bounds.Size.Y * 0.40f, lane);
        var bottomY = topY + bounds.Size.Y * 0.42f;
        var leftX = bounds.Position.X + bounds.Size.X * 0.16f;
        var rightX = bounds.Position.X + bounds.Size.X;
        var outX = rightX + 78f;
        var start = origin ?? new Vector2(outX, topY);
        return
        [
            start,
            new Vector2(outX, topY),
            new Vector2(rightX - 8f, topY),
            new Vector2(leftX, topY),
            new Vector2(leftX, (topY + bottomY) * 0.5f),
            new Vector2(leftX, bottomY),
            new Vector2(rightX, bottomY),
            new Vector2(outX + 40f, bottomY),
        ];
    }
}
