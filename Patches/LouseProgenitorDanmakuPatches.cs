using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Monsters;

namespace BBT_STR.Patches;

[HarmonyPatch]
internal static class LouseProgenitorDanmakuPatches
{
    [HarmonyPrefix]
    [HarmonyPatch(typeof(LouseProgenitor), "WebMove")]
    private static bool WebPrefix(LouseProgenitor __instance, ref Task __result) =>
        Replace(__instance, DanmakuLouseWebPattern.PatternId, 9, 10, ref __result);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(LouseProgenitor), "PounceMove")]
    private static bool PouncePrefix(LouseProgenitor __instance, ref Task __result) =>
        Replace(__instance, DanmakuLousePouncePattern.PatternId, 14, 16, ref __result);

    private static bool Replace(LouseProgenitor louse, int pattern, int normalDamage, int deadlyDamage, ref Task result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(louse))
            return true;

        var damage = AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, deadlyDamage, normalDamage);
        result = DanmakuPhase.RunAsync(
            () => DanmakuPatternResolver.RunForMoveAsync(louse, pattern, damage),
            DanmakuArenaOpenConfig.Default with { SoulColor = DanmakuSoulColor.Red });
        return false;
    }
}
