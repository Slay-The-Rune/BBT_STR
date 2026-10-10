using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;

namespace BBT_STR.Patches;

/// <summary>原版 <see cref="Mawler"/> 弹幕化：爪击 <c>id=33</c>、狂乱撕扯 <c>id=34</c>。怒吼不进弹场。</summary>
internal static class MawlerDanmakuMoves
{
    internal const int ClawDanmakuPatternId = 33;

    internal const int RipDanmakuPatternId = 34;

    internal static int GetClawDamage() =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 5, 4);

    internal static int GetRipDamage() => 10;

    internal static Task RunClaw(Mawler mawler, IReadOnlyList<Creature> targets)
    {
        RequestCorridor();
        return DanmakuPhase.RunAsync(() => ClawAsync(mawler, targets));
    }

    internal static Task RunRip(Mawler mawler, IReadOnlyList<Creature> targets)
    {
        RequestCorridor();
        return DanmakuPhase.RunAsync(() => RipAsync(mawler, targets));
    }

    private static Task ClawAsync(Mawler mawler, IReadOnlyList<Creature> targets)
    {
        _ = targets;
        return DanmakuPatternResolver.RunForMoveAsync(mawler, ClawDanmakuPatternId, GetClawDamage());
    }

    private static Task RipAsync(Mawler mawler, IReadOnlyList<Creature> targets)
    {
        _ = targets;
        return DanmakuPatternResolver.RunForMoveAsync(mawler, RipDanmakuPatternId, GetRipDamage());
    }

    private static void RequestCorridor() =>
        DanmakuArenaHost.RequestOuterSize(DanmakuMawlerCorridor.ComputeOuterSize(), allowThinHeight: true);
}

[HarmonyPatch(typeof(Mawler), "ClawMove")]
internal static class MawlerClawDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(Mawler __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = MawlerDanmakuMoves.RunClaw(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(Mawler), "RipAndTearMove")]
internal static class MawlerRipAndTearDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(Mawler __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = MawlerDanmakuMoves.RunRip(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(Mawler), "GenerateMoveStateMachine")]
internal static class MawlerIntentDisplayPatch
{
    private static readonly MethodInfo SetIntentsMethod =
        typeof(MoveState).GetProperty(nameof(MoveState.Intents))?.GetSetMethod(nonPublic: true)
        ?? throw new InvalidOperationException("MoveState.Intents setter is missing.");

    [HarmonyPostfix]
    private static void Postfix(ref MonsterMoveStateMachine __result)
    {
        if (__result.States.TryGetValue("RIP_AND_TEAR_MOVE", out var ripState) && ripState is MoveState ripMove)
            SetIntentsMethod.Invoke(ripMove, [new AbstractIntent[] { new SingleAttackIntent(MawlerDanmakuMoves.GetRipDamage()) }]);
    }
}
