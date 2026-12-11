using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Models.Monsters;

namespace BBT_STR.Patches;

[HarmonyPatch]
internal static class TunnelerDanmakuPatches
{
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Tunneler), "BiteMove")]
    private static bool BitePrefix(Tunneler __instance, ref Task __result) =>
        ReplaceAttack(__instance, DanmakuTunnelerBitePattern.PatternId, 13, 15, ref __result);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Tunneler), "FromBelowMove")]
    private static bool FromBelowPrefix(Tunneler __instance, ref Task __result) =>
        ReplaceAttack(__instance, DanmakuTunnelerFromBelowPattern.PatternId, 24, 28, ref __result);

    private static bool ReplaceAttack(Tunneler tunneler, int pattern, int normalDamage, int deadlyDamage, ref Task result)
    {
        if (tunneler.CombatState?.Encounter is not TunnelerWeak || !DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(tunneler))
            return true;

        tunneler.IsStunned = false;
        var damage = AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, deadlyDamage, normalDamage);
        var openingPattern = DanmakuDebugOverride.TryPeekPending(out var overrideId, out _) ? overrideId : pattern;
        var opening = openingPattern == DanmakuTunnelerFromBelowPattern.PatternId
            ? DanmakuTunnelerFromBelowPattern.OpeningConfig()
            : null;
        result = DanmakuPhase.RunAsync(() => DanmakuPatternResolver.RunForMoveAsync(tunneler, pattern, damage), opening);
        return false;
    }
}
