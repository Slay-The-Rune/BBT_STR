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
    private static readonly Func<BowlbugSilk, int> SilkDamage = AccessTools.MethodDelegate<Func<BowlbugSilk, int>>(
        AccessTools.PropertyGetter(typeof(BowlbugSilk), "ThrashDamage"));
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
        await RunRedSoulMoveAsync(rock, DanmakuBowlbugHeadbuttPattern.PatternId, BowlbugRock.HeadbuttDamage);
        await DanmakuBowlbugRockPosition.AlignAfterArenaAsync(rock);
    }

    private static Task RunRedSoulMoveAsync(MonsterModel monster, int patternId, int damage)
    {
        var opening = DanmakuDebugOverride.TryPeekPending(out var pending, out _) && pending != patternId
            ? DanmakuArenaOpenConfig.Default
            : DanmakuArenaOpenConfig.Default with { SoulColor = DanmakuSoulColor.Red };
        return DanmakuPhase.RunAsync(() => DanmakuPatternResolver.RunForMoveAsync(monster, patternId, damage), opening);
    }

    internal static void RecordRiders(ICombatState combat, DanmakuBowlbugHeadbuttPlan.Rider[] riders)
    {
        Joined.Remove(combat);
        Joined.Add(combat, new(combat.RoundNumber, riders));
    }

    private static bool RodeThisTurn(MonsterModel monster) =>
        monster.CombatState is { } combat && Joined.TryGetValue(combat, out var joined)
        && joined.Round == combat.RoundNumber && joined.Riders.Any(r => r.Monster == monster && r.Move == monster.NextMove.Id);

    // 同族可以在 RecordRiders 之前进入招式前缀，先按石虫本回合的头槌意图确认联演。
    private static bool WillRideHeadbutt(MonsterModel monster)
    {
        if (RodeThisTurn(monster))
            return true;
        if (!DanmakuBowlbugHeadbuttPlan.IsRider(monster) || monster.CombatState is not { } combat)
            return false;
        if (DanmakuDebugOverride.TryPeekPending(out var pending, out _)
            && pending != DanmakuBowlbugHeadbuttPattern.PatternId)
            return false;
        return combat.Enemies.Any(e => e.IsAlive
            && DanmakuMonsterKinds.IsBowlbugHeadbutt(e.Monster)
            && DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(e.Monster));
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
        if (!WillRideHeadbutt(egg))
            await RunRedSoulMoveAsync(egg, DanmakuBowlbugBitePattern.PatternId, DanmakuBowlbugHeadbuttPlan.BiteDamage(egg));
        if (egg.Creature.IsAlive && DanmakuPhase.IsCurrentCombat(egg.CombatState))
            await CreatureCmd.GainBlock(egg.Creature, ProtectBlock(egg), ValueProp.Move, null);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(BowlbugNectar), "ThrashMove")]
    private static bool NectarThrash(BowlbugNectar __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;
        __result = WillRideHeadbutt(__instance)
            ? Task.CompletedTask
            : RunRedSoulMoveAsync(__instance, DanmakuBowlbugHoneyPattern.PatternId,
                DanmakuBowlbugHeadbuttPlan.NectarDamage(__instance));
        return false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(BowlbugSilk), "ThrashMove")]
    private static bool SilkThrash(BowlbugSilk __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;
        if (WillRideHeadbutt(__instance))
        {
            __result = Task.CompletedTask;
            return false;
        }
        __result = RunRedSoulMoveAsync(__instance, DanmakuBowlbugBitePattern.PatternId, SilkDamage(__instance));
        return false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(BowlbugSilk), "SpitMove")]
    private static bool SilkSpit(BowlbugSilk __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;
        if (WillRideHeadbutt(__instance))
        {
            __result = Task.CompletedTask;
            return false;
        }
        __result = RunRedSoulMoveAsync(__instance, DanmakuBowlbugSpitPattern.PatternId, 0);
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
