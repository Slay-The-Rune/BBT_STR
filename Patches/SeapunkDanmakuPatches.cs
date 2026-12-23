using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Models.Monsters;

namespace BBT_STR.Patches;

[HarmonyPatch]
internal static class SeapunkDanmakuPatches
{
    private static bool Active(Seapunk enemy) => enemy.CombatState?.Encounter is SeapunkWeak
        && DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(enemy);

    [HarmonyPrefix, HarmonyPatch(typeof(Seapunk), "SeaKickMove")]
    private static bool Kick(Seapunk __instance, ref Task __result)
    {
        if (!Active(__instance)) return true;
        var damage = AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 13, 11);
        __result = DanmakuPhase.RunAsync(
            () => DanmakuPatternResolver.RunForMoveAsync(__instance, SeapunkScore.Kick, damage),
            SeapunkPattern.Opening());
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(Seapunk), "SpinningKickMove")]
    private static bool Spin(Seapunk __instance, ref Task __result)
    {
        if (!Active(__instance)) return true;
        __result = DanmakuPhase.RunAsync(
            () => DanmakuPatternResolver.RunForMoveAsync(__instance, SeapunkScore.Spin, 2),
            SeapunkPattern.Opening());
        return false;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Seapunk), "BubbleBurpMove")]
    private static void Bubbles(Seapunk __instance, ref Task __result)
    {
        if (Active(__instance)) __result = AfterBubbles(__instance, __result);
    }

    private static async Task AfterBubbles(Seapunk enemy, Task original)
    {
        var combat = enemy.CombatState;
        await original;
        if (DanmakuPhase.IsCurrentCombat(combat)) DanmakuStrengthenCounter.Increment();
    }
}
