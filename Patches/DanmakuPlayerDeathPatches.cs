using System.Threading.Tasks;
using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;

namespace BBT_STR.Patches;

/// <summary>
/// 弹幕战内任意致死（弹幕 / 毒 / 卡牌 / 敌人攻击等）均走灵魂碎裂与再战/放弃。
/// </summary>
[HarmonyPatch(typeof(CreatureCmd), "KillWithoutCheckingWinCondition")]
internal static class DanmakuPlayerDeathPresentationPatch
{
    [HarmonyPostfix]
    private static async Task Postfix(Task __result, Creature creature)
    {
        await __result;

        if (creature?.Player == null || !creature.IsDead)
            return;

        if (!ShouldHandlePlayerDeath())
            return;

        DanmakuDeathHandler.NotifyPlayerDeath(creature);
    }

    private static bool ShouldHandlePlayerDeath()
    {
        var combatManager = CombatManager.Instance;
        if (combatManager is not { IsInProgress: true })
            return false;

        return DanmakuCombatGate.WasDanmakuCombat(combatManager.DebugOnlyGetState());
    }
}
