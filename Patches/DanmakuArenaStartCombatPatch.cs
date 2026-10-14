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
    private static void Prefix()
    {
        DanmakuCombatGate.ClearDanmakuCombatNote();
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

        DanmakuCombatGate.NoteDanmakuCombatStarted();
        BBT_STR.Achievements.StrAchievementTracker.OnDanmakuCombatStarted();
        DanmakuTensionPoints.Reset();
        DanmakuCombatPerformance.Reset();
        DanmakuTutorialState.OnDanmakuCombatStarted();
        await DanmakuTutorialState.EnsureActPowerAsync(combatState);
    }
}
