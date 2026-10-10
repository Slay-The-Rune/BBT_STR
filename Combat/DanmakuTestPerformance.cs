using System.Linq;
using System.Threading.Tasks;
using BBT_STR.Encounters;
using BBT_STR.Monsters;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Vfx;

namespace BBT_STR.Combat;

/// <summary>
/// 测试弹幕遭遇战专属演出（冻结，不再扩展）。通用教程见 <see cref="DanmakuCombatPerformance"/>。
/// </summary>
internal static class DanmakuTestPerformance
{
    private const string EnemyIntroLineKey = "BBT_STR_MONSTER_TEST_DANMAKU_ENEMY.intro.soulDemand";

    /// <summary>首场入场后播放测试怪物台词「交出你的灵魂」（仅 <see cref="TestDanmakuEncounter"/>）。</summary>
    internal static async Task TryPlaySoulDemandLineAsync(ICombatState combatState)
    {
        if (combatState.Encounter is not TestDanmakuEncounter)
            return;

        var enemyCreature = combatState.Enemies
            .FirstOrDefault(enemy => enemy.Monster is TestDanmakuEnemy);

        if (enemyCreature == null)
            return;

        await PlayEnemyLineAndWaitAsync(
            enemyCreature,
            MonsterModel.L10NMonsterLookup(EnemyIntroLineKey),
            VfxColor.Red);
    }

    private static async Task PlayEnemyLineAndWaitAsync(Creature speaker, LocString line, VfxColor color)
    {
        var bubble = TalkCmd.Play(line, speaker, color);
        if (bubble == null)
            return;

        await DanmakuFrameWait.WaitSecondsAsync((float)System.Math.Max(0.5, bubble.SecondsToDisplay));
    }
}
