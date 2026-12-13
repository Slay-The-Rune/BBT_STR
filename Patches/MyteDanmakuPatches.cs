using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;

namespace BBT_STR.Patches;

[HarmonyPatch]
internal static class MyteDanmakuPatches
{
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Myte), "ToxicMove")]
    private static bool Toxic(Myte __instance, ref Task __result) =>
        Replace(__instance, DanmakuMyteToxicPattern.PatternId, 0, 0, ref __result);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Myte), "BiteMove")]
    private static bool Bite(Myte __instance, ref Task __result) =>
        Replace(__instance, DanmakuMyteBitePattern.PatternId, 13, 15, ref __result);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Myte), "SuckMove")]
    private static bool Suck(Myte __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = SuckAsync(__instance);
        return false;
    }

    private static async Task SuckAsync(Myte mite)
    {
        var damage = AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 6, 4);
        var strength = AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 3, 2);
        await DanmakuPhase.RunAsync(
            () => DanmakuPatternResolver.RunForMoveAsync(mite, DanmakuMyteSuckPattern.PatternId, damage),
            RedBox());
        if (!await DanmakuTurnSettlementSync.WaitForHitsAsync(mite.CombatState) || !mite.Creature.IsAlive)
            return;

        await PowerCmd.Apply<StrengthPower>(
            new ThrowingPlayerChoiceContext(), mite.Creature, strength, mite.Creature, null);
        DanmakuStrengthenCounter.Increment();
    }

    private static bool Replace(Myte mite, int pattern, int normalDamage, int deadlyDamage, ref Task result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(mite))
            return true;

        var damage = normalDamage == deadlyDamage
            ? normalDamage
            : AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, deadlyDamage, normalDamage);
        result = DanmakuPhase.RunAsync(
            () => DanmakuPatternResolver.RunForMoveAsync(mite, pattern, damage),
            RedBox());
        return false;
    }

    private static DanmakuArenaOpenConfig RedBox() =>
        DanmakuArenaOpenConfig.Default with { SoulColor = DanmakuSoulColor.Red };
}
