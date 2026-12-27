using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace BBT_STR.Patches;

[HarmonyPatch]
internal static class ThievingHopperDanmakuPatches
{
    [HarmonyPostfix]
    [HarmonyPatch(typeof(NCreatureVisuals), nameof(NCreatureVisuals.SetUpSkin))]
    private static void TintAntennae(NCreatureVisuals __instance, MegaCrit.Sts2.Core.Models.MonsterModel __0)
    {
        if (__0 is ThievingHopper && __instance.SpineBody is { } spine)
            DanmakuHopperAntenna.Tint(spine);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(ThievingHopper), "ThieveryMove")]
    private static bool ThieveryPrefix(ThievingHopper __instance, ref Task __result) =>
        ReplaceAttack(__instance, DanmakuHopperTheftPattern.PatternId, 17, 19, ref __result);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(ThievingHopper), "HatTrickMove")]
    private static bool HatTrickPrefix(ThievingHopper __instance, ref Task __result) =>
        ReplaceAttack(__instance, DanmakuHopperHatPattern.PatternId, 21, 23, ref __result);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(ThievingHopper), "NabMove")]
    private static bool NabPrefix(ThievingHopper __instance, ref Task __result) =>
        ReplaceAttack(__instance, DanmakuHopperNabPattern.PatternId, 14, 16, ref __result);

    private static bool ReplaceAttack(ThievingHopper hopper, int pattern, int normalDamage, int deadlyDamage, ref Task result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(hopper))
            return true;

        var damage = AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, deadlyDamage, normalDamage);
        var openingPattern = DanmakuDebugOverride.TryPeekPending(out var overrideId, out _) ? overrideId : pattern;
        var opening = openingPattern == DanmakuHopperHatPattern.PatternId
            ? DanmakuArenaOpenConfig.Custom(new Vector2(480f, 480f))
            : DanmakuArenaOpenConfig.Default;
        if (openingPattern is >= DanmakuHopperTheftPattern.PatternId and <= DanmakuHopperNabPattern.PatternId)
            opening = opening with { SoulColor = DanmakuSoulColor.Red };
        result = DanmakuPhase.RunAsync(() => DanmakuPatternResolver.RunForMoveAsync(hopper, pattern, damage), opening);
        return false;
    }
}
