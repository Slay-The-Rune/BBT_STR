using System.Threading.Tasks;
using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Patches;

/// <summary>
/// 弹幕战开战：挂接 TP 条并给玩家发放 <see cref="Powers.ActPower"/>。
/// </summary>
[HarmonyPatch(typeof(CombatManager), "StartCombatInternal")]
internal static class DanmakuArenaStartCombatPatch
{
    [HarmonyPrefix]
    private static void Prefix(CombatManager __instance)
    {
        // In 0.115 the returned task spans the turn loop. A direct room
        // change can cancel that task without firing CombatEnded.
        DanmakuTensionPoints.Reset();
        DanmakuCombatGate.ClearDanmakuCombatNote();
        // Some monsters can only be recognized before the game detaches
        // their CombatState on death. Keep the note for CombatEnded.
        if (DanmakuCombatGate.IsDanmakuCombat(__instance.DebugOnlyGetState()))
            DanmakuCombatGate.NoteDanmakuCombatStarted();
        DanmakuInkletBilliardMemory.Clear();
    }

    [HarmonyPostfix]
    private static async Task Postfix(Task __result, CombatManager __instance)
    {
        await __result;

        var combatState = __instance.DebugOnlyGetState();
        if (!DanmakuCombatGate.IsDanmakuCombat(combatState))
            return;

        if (NCombatRoom.Instance == null)
            return;

        BBT_STR.Achievements.StrAchievementTracker.OnDanmakuCombatStarted();
        DanmakuCombatPerformance.Reset();
        DanmakuTutorialState.OnDanmakuCombatStarted();
        await DanmakuTutorialState.EnsureActPowerAsync(combatState);
    }
}
