using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;

namespace BBT_STR.Patches;

[HarmonyPatch]
internal static class ExoskeletonDanmakuPatches
{
    [HarmonyPostfix]
    [HarmonyPatch(typeof(CombatManager), nameof(CombatManager.AddCreature))]
    private static void SkitterIntent(Creature creature)
    {
        if (creature.Monster is Exoskeleton { MoveStateMachine: { } machine }
            && DanmakuExoskeletonTurn.IsEncounter(creature.CombatState)
            && machine.States.TryGetValue(DanmakuExoskeletonTurn.SkitterMove, out var state) && state is MoveState move)
        {
            AccessTools.PropertySetter(typeof(MoveState), nameof(MoveState.Intents)).Invoke(move,
                [new AbstractIntent[] { new SingleAttackIntent(DanmakuExoskeletonTurn.SkitterDamage) }]);
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Exoskeleton), "SkitterMove")]
    private static bool Skitter(Exoskeleton __instance, ref Task __result) =>
        Attack(__instance, DanmakuExoskeletonScore.SkitterId, ref __result);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Exoskeleton), "MandiblesMove")]
    private static bool Mandibles(Exoskeleton __instance, ref Task __result) =>
        Attack(__instance, DanmakuExoskeletonScore.MandiblesId, ref __result);

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Exoskeleton), "EnrageMove")]
    private static void Enrage(Exoskeleton __instance, ref Task __result)
    {
        if (DanmakuExoskeletonTurn.IsEncounter(__instance.CombatState)
            && DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            __result = DanmakuExoskeletonTurn.RecordEnrageAsync(__instance.CombatState, __result);
    }

    private static bool Attack(Exoskeleton monster, int pattern, ref Task result)
    {
        if (!DanmakuExoskeletonTurn.IsEncounter(monster.CombatState)
            || !DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(monster))
            return true;

        result = DanmakuExoskeletonTurn.RunAsync(monster, pattern);
        return false;
    }
}
