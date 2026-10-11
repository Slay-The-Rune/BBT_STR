using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;

namespace BBT_STR.Patches;

/// <summary>
/// 藤蔓蹒跚者意图：挥击改为单次 6(7)，大啃改为 9。紧绕藤蔓原版已是 8(9) + 缠结 1。
/// </summary>
internal static class VineShamblerIntents
{
    internal static int SwipeDamage =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 7, 6);

    internal const int ChompDamage = 9;
}

[HarmonyPatch(typeof(VineShambler), "ChompDamage", MethodType.Getter)]
internal static class VineShamblerChompDamagePatch
{
    [HarmonyPostfix]
    private static void Postfix(ref int __result) => __result = VineShamblerIntents.ChompDamage;
}

[HarmonyPatch(typeof(VineShambler), "GenerateMoveStateMachine")]
internal static class VineShamblerSwipeIntentPatch
{
    private static readonly MethodInfo SetIntentsMethod =
        typeof(MoveState).GetProperty(nameof(MoveState.Intents))?.GetSetMethod(nonPublic: true)
        ?? throw new InvalidOperationException("MoveState.Intents setter is missing.");

    [HarmonyPostfix]
    private static void Postfix(ref MonsterMoveStateMachine __result)
    {
        if (__result.States.TryGetValue("SWIPE_MOVE", out var state) && state is MoveState swipe)
        {
            SetIntentsMethod.Invoke(
                swipe,
                [new AbstractIntent[] { new SingleAttackIntent(VineShamblerIntents.SwipeDamage) }]);
        }
    }
}

/// <summary>挥击进入弹幕 <c>id=48</c>，复用蛮兽爪击。</summary>
[HarmonyPatch(typeof(VineShambler), "SwipeMove")]
internal static class VineShamblerSwipeMovePatch
{
    [HarmonyPrefix]
    private static bool Prefix(VineShambler __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        _ = targets;
        DanmakuArenaHost.RequestOuterSize(
            DanmakuMawlerCorridor.ComputeOuterSize(),
            allowThinHeight: true);
        __result = DanmakuPhase.RunAsync(() =>
            DanmakuPatternResolver.RunForMoveAsync(
                __instance,
                DanmakuVineShamblerSwipePattern.PatternId,
                VineShamblerIntents.SwipeDamage));
        return false;
    }
}

/// <summary>大啃进入弹幕 <c>id=50</c>。伤害沿用 <see cref="VineShamblerIntents.ChompDamage"/>。</summary>
[HarmonyPatch(typeof(VineShambler), "ChompMove")]
internal static class VineShamblerChompMovePatch
{
    [HarmonyPrefix]
    private static bool Prefix(VineShambler __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        _ = targets;
        __result = DanmakuPhase.RunAsync(() =>
            DanmakuPatternResolver.RunForMoveAsync(
                __instance,
                DanmakuVineShamblerChompPattern.PatternId,
                VineShamblerIntents.ChompDamage));
        return false;
    }
}
