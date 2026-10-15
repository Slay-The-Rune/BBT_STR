using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;

namespace BBT_STR.Patches;

/// <summary>
/// 原版墨宝：刺击 <c>id=74</c>、旋风 <c>id=75</c> 共用同一弹幕。
/// 伤害沿用原版单次数值 3(4) / 2(3)。锐利凝视退出意图链，刺击与旋风严格交替。
/// 左右开局仍是刺击，中间（<c>MiddleInklet</c>）开局仍是旋风，不改初始状态。
/// </summary>
internal static class InkletDanmakuMoves
{
    internal static int JabDamage =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 4, 3);

    internal static int WhirlwindDamage =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 3, 2);

    internal static Task RunJab(MonsterModel inklet, IReadOnlyList<Creature> targets)
    {
        _ = targets;
        return DanmakuPhase.RunAsync(() =>
            DanmakuPatternResolver.RunForMoveAsync(inklet, DanmakuInkletPattern.JabPatternId, JabDamage));
    }

    internal static Task RunWhirlwind(MonsterModel inklet, IReadOnlyList<Creature> targets)
    {
        _ = targets;
        return DanmakuPhase.RunAsync(() =>
            DanmakuPatternResolver.RunForMoveAsync(inklet, DanmakuInkletPattern.WhirlwindPatternId, WhirlwindDamage));
    }
}

[HarmonyPatch(typeof(Inklet), "JabMove")]
internal static class InkletJabDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(Inklet __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = InkletDanmakuMoves.RunJab(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(Inklet), "WhirlwindMove")]
internal static class InkletWhirlwindDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(Inklet __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = InkletDanmakuMoves.RunWhirlwind(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(Inklet), "GenerateMoveStateMachine")]
internal static class InkletMoveChainPatch
{
    private static readonly MethodInfo SetIntentsMethod =
        typeof(MoveState).GetProperty(nameof(MoveState.Intents))?.GetSetMethod(nonPublic: true)
        ?? throw new InvalidOperationException("MoveState.Intents setter is missing.");

    [HarmonyPostfix]
    private static void Postfix(ref MonsterMoveStateMachine __result)
    {
        var jab = Find(__result, "JAB_MOVE", "JAB");
        var whirl = Find(__result, "WHIRLWIND_MOVE", "WHIRLWIND");
        if (jab == null || whirl == null)
        {
            MainFile.Logger.Warn("Inklet move chain: JAB/WHIRLWIND state was not found; Piercing Gaze was left in place.");
            return;
        }

        jab.FollowUpState = whirl;
        whirl.FollowUpState = jab;
        SetIntents(jab, new SingleAttackIntent(InkletDanmakuMoves.JabDamage));
        SetIntents(whirl, new SingleAttackIntent(InkletDanmakuMoves.WhirlwindDamage));
    }

    private static MoveState? Find(MonsterMoveStateMachine machine, params string[] ids)
    {
        foreach (var id in ids)
        {
            if (machine.States.TryGetValue(id, out var state) && state is MoveState move)
                return move;
        }

        return null;
    }

    private static void SetIntents(MoveState move, params AbstractIntent[] intents) =>
        SetIntentsMethod.Invoke(move, [intents]);
}
