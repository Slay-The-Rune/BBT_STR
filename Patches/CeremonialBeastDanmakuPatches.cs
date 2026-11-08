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
using MegaCrit.Sts2.Core.MonsterMoves;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using System.Reflection;

namespace BBT_STR.Patches;

/// <summary>
/// 原版仪式兽弹幕化。伤害：横冲直撞 12、踩踏 9、碾碎 11，进入 DeadlyEnemies 各 +2。
/// 横冲直撞走 id=61，结束后照原版 +2 力量。野兽咆哮是指定式 (62, 0)。63–64 没登记时走原版招式。
/// 强化计数只给横冲直撞选档。咆哮不读这个计数，也不把强化意图映射成 62 的难度。
/// </summary>
internal static class CeremonialBeastDanmakuMoves
{
    internal const int PlowPatternId = DanmakuCeremonialBeastPlowPattern.PatternId;

    internal const int BeastCryPatternId = DanmakuCeremonialBeastCryPattern.PatternId;

    /// <summary>正常遭遇写死的咆哮档。<c>dm</c> 可以换档，强化计数不能换。</summary>
    private const int AssignedCryDifficulty = 0;

    /// <summary>星星接触伤害，和意图上的 SingleAttackIntent(8) 是同一个字面量。结算不再打第二下。</summary>
    internal const int BeastCryStarDamage = DanmakuCeremonialBeastCryPattern.StarContactDamage;

    internal const int StompPatternId = 63;

    internal const int CrushPatternId = 64;

    /// <summary>原版 PlowStrength。</summary>
    private const int PlowStrength = 2;

    internal static int PlowDamage =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 14, 12);

    internal static int StompDamage =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 11, 9);

    internal static int CrushDamage =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 13, 11);

    /// <summary>
    /// 横冲直撞。不触发原版 Plow 动画：那段动画自带位移，鹿由 pattern 自己挪。
    /// 开框前按这次要跑的档预备：先把鹿抬到框上（d=3 同时缩成一半并放出分身），
    /// d=0 再请求贴着玩家的小框，d≥1 直接用橙魂开框。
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

    /// <summary>
    /// 野兽咆哮：正常遭遇指定橙魂 (62, 0)。<c>dm</c> 覆盖优先且不钳制。
    /// 中带六站接触打 8；边框星是装饰，咆哮和特写不扣血。
    /// 结算只上 1 层耳鸣，不再打第二下 8。
    /// </summary>
    internal static async Task RunCry(CeremonialBeast beast, IReadOnlyList<Creature> targets)
    {
        // 出场动画会先画不透明内底。鹿要在那之前就钉在框上面，而且一直钉着。
        DanmakuCeremonialBeastRig.Prelift(
            beast,
            DanmakuCeremonialBeastCryPattern.BeastDrawZ,
            sustainAbove: true);
        DanmakuSoulColorOverride.TrySet(DanmakuSoulColor.Orange);
        try
        {
            await DanmakuPhase.RunAsync(() => RunAssignedCry(beast));
        }
        finally
        {
            // Pattern AdoptOrCreate+Restore owns the lifted rig; discard only if pattern never claimed it.
            DanmakuCeremonialBeastRig.DiscardPending();
        }

        if (beast.Creature.IsDead)
            return;

        await PowerCmd.Apply<RingingPower>(
            new ThrowingPlayerChoiceContext(),
            targets,
            1m,
            beast.Creature,
            null);
    }

    /// <summary>
    /// 指定式咆哮。必须在 <see cref="DanmakuPhase"/> 进入之后调用，那时 <c>dm</c> 已从 pending 移交。
    /// 有覆盖就原样执行，不经过 <see cref="DanmakuPatternResolver.ComputeEffectiveDifficulty"/>。
    /// 没有覆盖就固定 <see cref="AssignedCryDifficulty"/>，不读 <see cref="DanmakuStrengthenCounter"/>。
    /// </summary>
    private static Task RunAssignedCry(CeremonialBeast beast)
    {
        if (DanmakuDebugOverride.TryTakeConsumed(out var overrideId, out var overrideDifficulty))
        {
            var runner = DanmakuPatternResolver.ResolveRunner(overrideId, overrideDifficulty);
            return runner(beast, BeastCryStarDamage);
        }

        var assigned = DanmakuPatternResolver.ResolveRunner(BeastCryPatternId, AssignedCryDifficulty);
        return assigned(beast, BeastCryStarDamage);
    }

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
    /// 这次横冲直撞会跑哪一档。dm 覆盖还没移交，所以看 pending。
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

    /// <summary>横冲直撞带强化意图：结算完全局 d+1。</summary>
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
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        if (!DanmakuPatternRegistry.IsIdRegistered(CeremonialBeastDanmakuMoves.BeastCryPatternId))
            return true;

        __result = CeremonialBeastDanmakuMoves.RunCry(__instance, targets);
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

    /// <summary>碾碎带强化意图：不管走没走弹幕，结算完全局 d+1。</summary>
    [HarmonyPostfix]
    private static void Postfix(CeremonialBeast __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return;

        __result = CeremonialBeastDanmakuMoves.CountAfter(__result);
    }
}

[HarmonyPatch(typeof(CeremonialBeast), "GenerateMoveStateMachine")]
internal static class CeremonialBeastCryIntentPatch
{
    private static readonly MethodInfo SetIntentsMethod =
        typeof(MoveState).GetProperty(nameof(MoveState.Intents))?.GetSetMethod(nonPublic: true)
        ?? throw new InvalidOperationException("MoveState.Intents setter is missing.");

    /// <summary>
    /// Intent rewrite only — do NOT call DanmakuCombatGate.ShouldReplaceMoveWithDanmaku.
    /// GenerateMoveStateMachine runs during combat asset preload via GetIntents before
    /// Creature is bound; the gate touches CombatState→Creature and throws
    /// "Creature was accessed before it was set", aborting fight CEREMONIAL_BEAST_BOSS.
    /// Same pattern as VineShambler / Vantom intent Postfixes.
    /// </summary>
    [HarmonyPostfix]
    private static void Postfix(ref MonsterMoveStateMachine __result)
    {
        if (!DanmakuPatternRegistry.IsIdRegistered(CeremonialBeastDanmakuMoves.BeastCryPatternId))
            return;

        if (!__result.States.TryGetValue("BEAST_CRY_MOVE", out var state) || state is not MoveState cry)
            return;

        // 耳鸣 + 字面 8。DebuffIntent 没有力量类型参数；1 层 RingingPower 在 RunCry 结算，这里不再叠第二下 8。
        SetIntentsMethod.Invoke(
            cry,
            [new AbstractIntent[]
            {
                new DebuffIntent(),
                new SingleAttackIntent(CeremonialBeastDanmakuMoves.BeastCryStarDamage),
            }]);
    }
}