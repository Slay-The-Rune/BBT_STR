using System.Runtime.CompilerServices;
using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;

namespace BBT_STR.Patches;

[HarmonyPatch]
internal static class BowlbugDanmakuPatches
{
    private static readonly Func<BowlbugEgg, int> ProtectBlock = AccessTools.MethodDelegate<Func<BowlbugEgg, int>>(
        AccessTools.PropertyGetter(typeof(BowlbugEgg), "ProtectBlock"));
    private static readonly ConditionalWeakTable<ICombatState, JoinedHeadbutt> Joined = new();

    [HarmonyPrefix]
    [HarmonyPatch(typeof(BowlbugRock), "HeadbuttMove")]
    private static bool Headbutt(BowlbugRock __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;
        __result = HeadbuttAsync(__instance);
        return false;
    }

    private static async Task HeadbuttAsync(BowlbugRock rock)
    {
        var id = DanmakuBowlbugHeadbuttPattern.PatternId;
        var opening = DanmakuDebugOverride.TryPeekPending(out var pending, out _) && pending != id
            ? DanmakuArenaOpenConfig.Default
            : DanmakuArenaOpenConfig.Default with { SoulColor = DanmakuSoulColor.Red };
        await DanmakuPhase.RunAsync(() => DanmakuPatternResolver.RunForMoveAsync(rock, id, BowlbugRock.HeadbuttDamage), opening);
        await DanmakuBowlbugRockPosition.AlignAfterArenaAsync(rock);
    }

    internal static void RecordRiders(ICombatState combat, DanmakuBowlbugHeadbuttPlan.Rider[] riders)
    {
        Joined.Remove(combat);
        Joined.Add(combat, new(combat.RoundNumber, riders));
    }

    private static bool RodeThisTurn(MonsterModel monster) =>
        monster.CombatState is { } combat && Joined.TryGetValue(combat, out var joined)
        && joined.Round == combat.RoundNumber && joined.Riders.Any(r => r.Monster == monster && r.Move == monster.NextMove.Id);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(BowlbugEgg), "BiteMove")]
    private static bool EggBite(BowlbugEgg __instance, ref Task __result)
    {
        if (!RodeThisTurn(__instance))
            return true;
        __result = CreatureCmd.GainBlock(__instance.Creature, ProtectBlock(__instance), ValueProp.Move, null);
        return false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(BowlbugNectar), "ThrashMove")]
    private static bool NectarThrash(BowlbugNectar __instance, ref Task __result)
    {
        return SuppressRiderMove(__instance, ref __result);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(BowlbugSilk), "ThrashMove")]
    private static bool SilkThrash(BowlbugSilk __instance, ref Task __result) =>
        SuppressRiderMove(__instance, ref __result);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(BowlbugSilk), "SpitMove")]
    private static bool SilkSpit(BowlbugSilk __instance, ref Task __result) =>
        SuppressRiderMove(__instance, ref __result);

    private static bool SuppressRiderMove(MonsterModel monster, ref Task result)
    {
        if (!RodeThisTurn(monster))
            return true;
        result = Task.CompletedTask;
        return false;
    }

    // The weigh-in decides the stun before any projectile can alter a player's block.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(ImbalancedPower), nameof(ImbalancedPower.AfterDamageGiven))]
    private static bool Imbalanced(ImbalancedPower __instance, Creature? dealer, ref Task __result)
    {
        if (dealer != __instance.Owner || dealer?.Monster is not BowlbugRock rock
            || !DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(rock))
            return true;
        __result = Task.CompletedTask;
        return false;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(BowlbugRock), "DizzyMove")]
    private static void Dizzy(BowlbugRock __instance, ref Task __result) =>
        __result = DanmakuBowlbugRockPosition.ReturnDuringWakeAsync(__instance, __result);

    private sealed record JoinedHeadbutt(int Round, DanmakuBowlbugHeadbuttPlan.Rider[] Riders);
}
