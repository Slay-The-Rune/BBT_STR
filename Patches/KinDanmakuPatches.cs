using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using BBT_STR.Powers;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace BBT_STR.Patches;

[HarmonyPatch]
internal static class KinDanmakuPatches
{
    [HarmonyPrefix, HarmonyPatch(typeof(KinFollower), "QuickSlashMove")]
    private static bool Slash(KinFollower __instance, ref Task __result) =>
        Follower(__instance, KinMove.Slash, ref __result);

    [HarmonyPrefix, HarmonyPatch(typeof(KinFollower), "BoomerangMove")]
    private static bool Throw(KinFollower __instance, ref Task __result) =>
        Follower(__instance, KinMove.Throw, ref __result);

    private static bool Follower(KinFollower follower, KinMove move, ref Task result)
    {
        if (!DanmakuKinTurn.Applies(follower)) return true;
        result = DanmakuKinTurn.Attack(follower, move);
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(KinPriest), "OrbOfFrailtyMove")]
    private static bool Frail(KinPriest __instance, IReadOnlyList<Creature> targets, ref Task __result) =>
        Orb(__instance, targets, KinMove.Frail, ref __result);

    [HarmonyPrefix, HarmonyPatch(typeof(KinPriest), "OrbOfWeaknessMove")]
    private static bool Weak(KinPriest __instance, IReadOnlyList<Creature> targets, ref Task __result) =>
        Orb(__instance, targets, KinMove.Weak, ref __result);

    private static bool Orb(KinPriest priest, IReadOnlyList<Creature> targets, KinMove move, ref Task result)
    {
        if (!DanmakuKinTurn.Applies(priest)) return true;
        result = ApplyOrbAsync(priest, targets, move);
        return false;
    }

    private static async Task ApplyOrbAsync(KinPriest priest, IReadOnlyList<Creature> targets, KinMove move)
    {
        var combat = priest.CombatState;
        await DanmakuKinTurn.Attack(priest, move);
        if (!DanmakuPhase.IsCurrentCombat(combat) || priest.Creature.IsDead) return;
        var living = targets.Where(c => c.IsAlive).ToArray();
        if (living.Length == 0) return;
        if (move == KinMove.Frail)
            await PowerCmd.Apply<FrailPower>(new ThrowingPlayerChoiceContext(), living, 1m, priest.Creature, null);
        else
            await PowerCmd.Apply<WeakPower>(new ThrowingPlayerChoiceContext(), living, 1m, priest.Creature, null);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(KinPriest), "BeamMove")]
    private static bool Beam(KinPriest __instance, ref Task __result)
    {
        if (!DanmakuKinTurn.Applies(__instance)) return true;
        __result = DanmakuKinTurn.Attack(__instance, KinMove.Beam);
        return false;
    }

    // Start before the room removes the priest and before the native minion deaths.
    [HarmonyPostfix, HarmonyPatch(typeof(NCreature), nameof(NCreature.StartDeathAnim))]
    private static void Exit(NCreature __instance, bool shouldRemove)
    {
        if (shouldRemove && __instance.Entity.Monster is KinPriest priest && DanmakuKinTurn.Applies(priest)
            && !FreezePower.IsExecuting(__instance.Entity))
            KinFarewell.Play(__instance, priest, DanmakuKinTurn.MemoryOf(priest));
    }

    // Let both buffs run natively, preserving the speech, power hooks and ascension scaling.
    [HarmonyPostfix, HarmonyPatch(typeof(KinPriest), "RitualMove")]
    private static void Ritual(KinPriest __instance, ref Task __result)
    {
        if (DanmakuKinTurn.Applies(__instance))
            __result = AfterRitual(__instance, __result);
    }

    private static async Task AfterRitual(KinPriest priest, Task original)
    {
        var combat = priest.CombatState;
        await original;
        if (DanmakuPhase.IsCurrentCombat(combat)) DanmakuStrengthenCounter.Increment();
    }
}
