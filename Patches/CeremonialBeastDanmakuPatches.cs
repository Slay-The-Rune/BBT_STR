using System.Collections.Generic;
using System.Threading.Tasks;
using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;

namespace BBT_STR.Patches;

/// <summary>
/// 原版仪式兽：横冲直撞 12、踩踏 9、碾碎 11。进阶 <c>DeadlyEnemies</c> 仍在这之上 +2。
/// 力量、循环、<c>PlowPower</c>、<c>RingingPower</c> 不改。
/// 弹幕 <c>61/62/63/64</c>。62–64 还没规格时走原版招式，避免把战斗卡死。
/// 强化计数只计横冲直撞和碾碎。
/// </summary>
internal static class CeremonialBeastDanmakuMoves
{
    internal const int PlowPatternId = DanmakuCeremonialBeastPlowPattern.PatternId;

    internal const int BeastCryPatternId = 62;

    internal const int StompPatternId = 63;

    internal const int CrushPatternId = 64;

    internal static int PlowDamage =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 14, 12);

    internal static int StompDamage =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 11, 9);

    internal static int CrushDamage =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 13, 11);

    internal static async Task RunPlow(CeremonialBeast beast, IReadOnlyList<Creature> targets)
    {
        _ = targets;
        DanmakuCeremonialBeastPresentation.SetInMidCharge(beast, true);
        DanmakuCeremonialBeastPresentation.PlayPlowSfx();
        if (!beast.Creature.IsDead)
            _ = CreatureCmd.TriggerAnim(beast.Creature, "Plow", 0f);

        if (WantsOrangeOpening())
            DanmakuSoulColorOverride.TrySet(DanmakuSoulColor.Orange);

        try
        {
            await DanmakuPhase.RunAsync(() =>
                DanmakuPatternResolver.RunForMoveAsync(beast, PlowPatternId, PlowDamage));
        }
        finally
        {
            DanmakuCeremonialBeastPresentation.SetInMidCharge(beast, false);
        }

        if (beast.Creature.IsDead)
            return;

        await PowerCmd.Apply<StrengthPower>(
            new ThrowingPlayerChoiceContext(),
            beast.Creature,
            2m,
            beast.Creature,
            null);
    }

    internal static Task RunBound(CeremonialBeast beast, int patternId, int damage) =>
        DanmakuPhase.RunAsync(() => DanmakuPatternResolver.RunForMoveAsync(beast, patternId, damage));

    private static bool WantsOrangeOpening()
    {
        if (DanmakuDebugOverride.TryPeekConsumed(out var id, out var difficulty))
            return id == PlowPatternId && difficulty >= 1;

        return DanmakuPatternResolver.ComputeEffectiveDifficulty(PlowPatternId, DanmakuStrengthenCounter.Count) >= 1;
    }
}

[HarmonyPatch(typeof(CeremonialBeast), "PlowDamage", MethodType.Getter)]
internal static class CeremonialBeastPlowDamagePatch
{
    [HarmonyPostfix]
    private static void Postfix(ref int __result) => __result = CeremonialBeastDanmakuMoves.PlowDamage;
}

[HarmonyPatch(typeof(CeremonialBeast), "StompDamage", MethodType.Getter)]
internal static class CeremonialBeastStompDamagePatch
{
    [HarmonyPostfix]
    private static void Postfix(ref int __result) => __result = CeremonialBeastDanmakuMoves.StompDamage;
}

[HarmonyPatch(typeof(CeremonialBeast), "CrushDamage", MethodType.Getter)]
internal static class CeremonialBeastCrushDamagePatch
{
    [HarmonyPostfix]
    private static void Postfix(ref int __result) => __result = CeremonialBeastDanmakuMoves.CrushDamage;
}

[HarmonyPatch(typeof(CeremonialBeast), "PlowMove")]
internal static class CeremonialBeastPlowMovePatch
{
    [HarmonyPrefix]
    private static bool Prefix(CeremonialBeast __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = CeremonialBeastDanmakuMoves.RunPlow(__instance, targets);
        return false;
    }

    [HarmonyPostfix]
    private static void Postfix(CeremonialBeast __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return;

        var move = __result;
        __result = CountAfter(move);
    }

    private static async Task CountAfter(Task move)
    {
        await move;
        DanmakuStrengthenCounter.Increment();
    }
}

[HarmonyPatch(typeof(CeremonialBeast), "BeastCryMove")]
internal static class CeremonialBeastCryMovePatch
{
    [HarmonyPrefix]
    private static bool Prefix(CeremonialBeast __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        _ = targets;
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        if (!DanmakuPatternRegistry.IsIdRegistered(CeremonialBeastDanmakuMoves.BeastCryPatternId))
            return true;

        __result = CeremonialBeastDanmakuMoves.RunBound(__instance, CeremonialBeastDanmakuMoves.BeastCryPatternId, 0);
        return false;
    }
}

[HarmonyPatch(typeof(CeremonialBeast), "StompMove")]
internal static class CeremonialBeastStompMovePatch
{
    [HarmonyPrefix]
    private static bool Prefix(CeremonialBeast __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        _ = targets;
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        if (!DanmakuPatternRegistry.IsIdRegistered(CeremonialBeastDanmakuMoves.StompPatternId))
            return true;

        __result = CeremonialBeastDanmakuMoves.RunBound(
            __instance,
            CeremonialBeastDanmakuMoves.StompPatternId,
            CeremonialBeastDanmakuMoves.StompDamage);
        return false;
    }
}

[HarmonyPatch(typeof(CeremonialBeast), "CrushMove")]
internal static class CeremonialBeastCrushMovePatch
{
    [HarmonyPrefix]
    private static bool Prefix(CeremonialBeast __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        _ = targets;
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        if (!DanmakuPatternRegistry.IsIdRegistered(CeremonialBeastDanmakuMoves.CrushPatternId))
            return true;

        __result = CeremonialBeastDanmakuMoves.RunBound(
            __instance,
            CeremonialBeastDanmakuMoves.CrushPatternId,
            CeremonialBeastDanmakuMoves.CrushDamage);
        return false;
    }

    [HarmonyPostfix]
    private static void Postfix(CeremonialBeast __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return;

        var move = __result;
        __result = CountAfter(move);
    }

    private static async Task CountAfter(Task move)
    {
        await move;
        DanmakuStrengthenCounter.Increment();
    }
}
