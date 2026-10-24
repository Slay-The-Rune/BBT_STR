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
/// 原版仪式兽弹幕化。伤害：横冲直撞 12、踩踏 9、碾碎 11，进阶 <c>DeadlyEnemies</c> 各 +2。
/// 横冲直撞走 <c>id=61</c>，结束后照原版 +2 力量。62–64 还没做，没登记时走原版招式。
/// 强化计数只算横冲直撞和碾碎这两个带强化意图的招式。
/// </summary>
internal static class CeremonialBeastDanmakuMoves
{
    internal const int PlowPatternId = DanmakuCeremonialBeastPlowPattern.PatternId;

    internal const int BeastCryPatternId = 62;

    internal const int StompPatternId = 63;

    internal const int CrushPatternId = 64;

    /// <summary>原版 <c>PlowStrength</c>。</summary>
    private const int PlowStrength = 2;

    internal static int PlowDamage =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 14, 12);

    internal static int StompDamage =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 11, 9);

    internal static int CrushDamage =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 13, 11);

    /// <summary>
    /// 横冲直撞。不触发原版 <c>Plow</c> 动画：那段动画自带位移，鹿由 pattern 自己挪。
    /// 开框前按这次要跑的档预备：先把鹿抬到框上（<c>d=3</c> 同时缩成一半并放出分身），
    /// <c>d=0</c> 再请求贴着玩家的小框，<c>d≥1</c> 直接用橙魂开框。
    /// </summary>
    internal static async Task RunPlow(CeremonialBeast beast)
    {
        try
        {
            PrepareOpening(beast);
            await DanmakuPhase.RunAsync(() =>
                DanmakuPatternResolver.RunForMoveAsync(beast, PlowPatternId, PlowDamage));
        }
        finally
        {
            // pattern 没接走的话，把开场前抬上去的鹿放回来。
            DanmakuCeremonialBeastRig.DiscardPending();
        }

        if (beast.Creature.IsDead)
            return;

        await PowerCmd.Apply<StrengthPower>(
            new ThrowingPlayerChoiceContext(),
            beast.Creature,
            PlowStrength,
            beast.Creature,
            null);
    }

    internal static Task RunBound(CeremonialBeast beast, int patternId, int damage) =>
        DanmakuPhase.RunAsync(() => DanmakuPatternResolver.RunForMoveAsync(beast, patternId, damage));

    private static void PrepareOpening(CeremonialBeast beast)
    {
        var difficulty = ResolveUpcomingDifficulty();
        // 出场动画会先画出不透明内底。鹿要在那之前就在框上面。
        if (difficulty >= 0)
            DanmakuCeremonialBeastPlowPattern.PreliftBeast(beast, difficulty);

        if (difficulty == 0)
            DanmakuCeremonialBeastPlowPattern.RequestOpeningBox(beast.Creature);
        else if (difficulty >= 1)
            DanmakuSoulColorOverride.TrySet(DanmakuSoulColor.Orange);
    }

    /// <summary>
    /// 这次横冲直撞会跑哪一档。<c>dm</c> 覆盖还没移交，所以看 pending；
    /// 覆盖的是别的 pattern 时返回 -1，什么都不预备。
    /// </summary>
    private static int ResolveUpcomingDifficulty()
    {
        if (DanmakuDebugOverride.TryPeekPending(out var id, out var difficulty))
            return id == PlowPatternId ? difficulty : -1;

        return DanmakuPatternResolver.ComputeEffectiveDifficulty(PlowPatternId, DanmakuStrengthenCounter.Count);
    }

    internal static async Task CountAfter(Task move)
    {
        await move;
        DanmakuStrengthenCounter.Increment();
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
        _ = targets;
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = CeremonialBeastDanmakuMoves.RunPlow(__instance);
        return false;
    }

    /// <summary>横冲直撞带强化意图：结算完全局 <c>d+1</c>。</summary>
    [HarmonyPostfix]
    private static void Postfix(CeremonialBeast __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return;

        __result = CeremonialBeastDanmakuMoves.CountAfter(__result);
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

    /// <summary>碾碎带强化意图：不管走没走弹幕，结算完全局 <c>d+1</c>。</summary>
    [HarmonyPostfix]
    private static void Postfix(CeremonialBeast __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return;

        __result = CeremonialBeastDanmakuMoves.CountAfter(__result);
    }
}