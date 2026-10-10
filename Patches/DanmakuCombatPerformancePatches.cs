using System.Collections.Generic;
using System.Threading.Tasks;
using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Hooks;

namespace BBT_STR.Patches;

[HarmonyPatch(typeof(Hook), nameof(Hook.BeforeSideTurnStart))]
internal static class DanmakuCombatPerformanceBeforeSideTurnStartPatch
{
    [HarmonyPostfix]
    private static void Postfix(
        ref Task __result,
        ICombatState combatState,
        CombatSide side,
        IReadOnlyList<Creature> participants)
    {
        if (!DanmakuCombatPerformance.IsActive(combatState))
            return;

        var prior = __result;
        __result = RunAsync(prior, combatState, side, participants);
    }

    private static async Task RunAsync(
        Task prior,
        ICombatState combatState,
        CombatSide side,
        IReadOnlyList<Creature> participants)
    {
        await prior;

        if (!combatState.IsLiveCombat())
            return;

        if (side == CombatSide.Player)
        {
            DanmakuTpBarHost.Show();
            await DanmakuTutorialState.EnsureActPowerAsync(combatState);
        }
    }
}

[HarmonyPatch(typeof(Hook), nameof(Hook.AfterSideTurnStart))]
internal static class DanmakuCombatPerformanceAfterSideTurnStartPatch
{
    [HarmonyPostfix]
    private static void Postfix(
        ref Task __result,
        ICombatState combatState,
        CombatSide side,
        IReadOnlyList<Creature> participants)
    {
        if (!DanmakuCombatPerformance.IsActive(combatState))
            return;

        var prior = __result;
        __result = RunAsync(prior, combatState, side);
    }

    private static async Task RunAsync(Task prior, ICombatState combatState, CombatSide side)
    {
        await prior;

        if (!combatState.IsLiveCombat() || side != CombatSide.Player)
            return;

        await DanmakuCombatPerformance.OnPlayerTurnStartedAsync(combatState);
    }
}
