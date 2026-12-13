using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.ValueProps;

namespace BBT_STR.Patches;

[HarmonyPatch]
internal static class BowlbugDanmakuPatches
{
    private static readonly Func<BowlbugEgg, int> ProtectBlock = AccessTools.MethodDelegate<Func<BowlbugEgg, int>>(
        AccessTools.PropertyGetter(typeof(BowlbugEgg), "ProtectBlock"));
    private static readonly Func<BowlbugSilk, int> SilkDamage = AccessTools.MethodDelegate<Func<BowlbugSilk, int>>(
        AccessTools.PropertyGetter(typeof(BowlbugSilk), "ThrashDamage"));

    [HarmonyPrefix]
    [HarmonyPatch(typeof(BowlbugRock), "HeadbuttMove")]
    private static bool Headbutt(BowlbugRock __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;
        __result = RunRedSoulMoveAsync(__instance, DanmakuBowlbugHeadbuttPattern.PatternId, BowlbugRock.HeadbuttDamage);
        return false;
    }

    private static Task RunRedSoulMoveAsync(MonsterModel monster, int patternId, int damage)
    {
        var opening = DanmakuDebugOverride.TryPeekPending(out var pending, out _) && pending != patternId
            ? DanmakuArenaOpenConfig.Default
            : DanmakuArenaOpenConfig.Default with { SoulColor = DanmakuSoulColor.Red };
        return DanmakuPhase.RunAsync(() => DanmakuPatternResolver.RunForMoveAsync(monster, patternId, damage), opening);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(BowlbugEgg), "BiteMove")]
    private static bool EggBite(BowlbugEgg __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;
        __result = EggBiteAsync(__instance);
        return false;
    }

    private static async Task EggBiteAsync(BowlbugEgg egg)
    {
        await RunRedSoulMoveAsync(egg, DanmakuBowlbugBitePattern.PatternId, DanmakuBowlbugHeadbuttPlan.BiteDamage(egg));
        if (await DanmakuTurnSettlementSync.WaitForHitsAsync(egg.CombatState) && egg.Creature.IsAlive)
            await CreatureCmd.GainBlock(egg.Creature, ProtectBlock(egg), ValueProp.Move, null);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(BowlbugNectar), "ThrashMove")]
    private static bool NectarThrash(BowlbugNectar __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;
        __result = RunRedSoulMoveAsync(__instance, DanmakuBowlbugHoneyPattern.PatternId,
            DanmakuBowlbugHeadbuttPlan.NectarDamage(__instance));
        return false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(BowlbugSilk), "ThrashMove")]
    private static bool SilkThrash(BowlbugSilk __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;
        __result = RunRedSoulMoveAsync(__instance, DanmakuBowlbugBitePattern.PatternId, SilkDamage(__instance));
        return false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(BowlbugSilk), "SpitMove")]
    private static bool SilkSpit(BowlbugSilk __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;
        __result = RunRedSoulMoveAsync(__instance, DanmakuBowlbugSpitPattern.PatternId, 0);
        return false;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(BowlbugRock), "DizzyMove")]
    private static void Dizzy(BowlbugRock __instance, ref Task __result) =>
        __result = DanmakuBowlbugRockPosition.WakeInPlaceAsync(__instance, __result);
}
