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
using System.Runtime.CompilerServices;

namespace BBT_STR.Patches;

/// <summary>
/// 原版仪式兽弹幕化。伤害：横冲直撞 12、踩踏 9、碾碎 11，进入 DeadlyEnemies 各 +2。
/// 横冲直撞走 id=61，结束后照原版 +2 力量。野兽咆哮走 id=62。踩踏走 id=63。
/// 碾碎走 id=64，结束后照原版 +3 力量（DeadlyEnemies +4）。63–64 没登记时走原版招式。
/// 每一招跑哪一档是设计时排好的（<see cref="PlowDifficultyAt"/>、<see cref="CycleDifficulty"/>），
/// 不读强化计数，也不看意图带不带强化。<c>dm</c> 覆盖优先且不钳制。
/// </summary>
internal static class CeremonialBeastDanmakuMoves
{
    internal const int PlowPatternId = DanmakuCeremonialBeastPlowPattern.PatternId;

    internal const int BeastCryPatternId = DanmakuCeremonialBeastCryPattern.PatternId;

    /// <summary>每只仪式兽自己的出招次数。跟着这场战斗的生物走，换一场战斗就是新的。</summary>
    private sealed class Schedule
    {
        internal int PlowRuns;

        /// <summary>已经开始过几轮（咆哮、踩踏、碾碎）。咆哮开新一轮。</summary>
        internal int CryCycles;
    }

    private static readonly ConditionalWeakTable<Creature, Schedule> Schedules = new();

    /// <summary>id=61 依次 0、1、2、3、4，之后 2、3、4 循环。</summary>
    internal static int PlowDifficultyAt(int run) => run < 5 ? Math.Max(0, run) : 2 + (run - 5) % 3;

    /// <summary>
    /// 二阶段一轮是 (62, 63, 64)，<paramref name="slot"/> 依次 0、1、2。
    /// 第 0 轮 000，第 1 轮 111，之后偶数轮 010、奇数轮 101 交替。
    /// </summary>
    internal static int CycleDifficulty(int cycle, int slot)
    {
        if (cycle <= 0)
            return 0;

        if (cycle == 1)
            return 1;

        var odd = cycle % 2;
        return slot == 1 ? 1 - odd : odd;
    }

    private static Schedule ScheduleOf(CeremonialBeast beast) => Schedules.GetOrCreateValue(beast.Creature);

    /// <summary>踩踏、碾碎读当前这一轮。还没咆哮过就当第 0 轮。</summary>
    private static int CurrentCycle(CeremonialBeast beast) => Math.Max(0, ScheduleOf(beast).CryCycles - 1);

    /// <summary>星星接触伤害，和意图上的 SingleAttackIntent(12) 是同一个字面量。结算不再打第二下。</summary>
    internal const int BeastCryStarDamage = DanmakuCeremonialBeastCryPattern.StarContactDamage;

    internal const int StompPatternId = 63;

    internal const int CrushPatternId = 64;

    /// <summary>原版 PlowStrength。</summary>
    private const int PlowStrength = 2;

    /// <summary>原版 CrushStrength。前缀替换掉整个 CrushMove，这一下要自己补。</summary>
    private static int CrushStrength =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 4, 3);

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
        var assigned = PlowDifficultyAt(ScheduleOf(beast).PlowRuns++);
        try
        {
            PrepareOpening(beast, assigned);
            await DanmakuPhase.RunAsync(() => RunAssigned(beast, PlowPatternId, assigned, PlowDamage));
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

    /// <summary>
    /// 踩踏（id=63，<paramref name="slot"/> 1）、碾碎（id=64，slot 2）按当前这一轮选档。
    /// 两招都是橙魂，鹿站在框顶，开框前先抬到框上。碾碎再请求封闭框、打开俯冲锁高，结束后照原版加力量。
    /// </summary>
    internal static async Task RunBound(CeremonialBeast beast, int patternId, int damage, int slot)
    {
        var assigned = CycleDifficulty(CurrentCycle(beast), slot);
        var upcoming = ResolveUpcoming(patternId, assigned);
        if (upcoming >= 0)
        {
            if (patternId == CrushPatternId)
                DanmakuCeremonialBeastCrushPattern.PrepareOpening();
            DanmakuCeremonialBeastRig.Prelift(
                beast,
                DanmakuCeremonialBeastCryPattern.BeastDrawZ,
                sustainAbove: true);
            DanmakuSoulColorOverride.TrySet(DanmakuSoulColor.Orange);
        }

        try
        {
            await DanmakuPhase.RunAsync(() => RunAssigned(beast, patternId, assigned, damage));
        }
        finally
        {
            DanmakuCeremonialBeastRig.DiscardPending();
            DanmakuOrangeSoulGameplay.EndDive();
        }

        if (patternId != CrushPatternId || beast.Creature.IsDead)
            return;

        await PowerCmd.Apply<StrengthPower>(
            new ThrowingPlayerChoiceContext(),
            beast.Creature,
            CrushStrength,
            beast.Creature,
            null);
    }

    /// <summary>
    /// 野兽咆哮：开新的一轮，按轮次选 62 的档。<c>dm</c> 覆盖优先且不钳制。
    /// 两档的星星接触打 12；d=0 包括上下边框星。咆哮和特写不扣血。
    /// 结算只上 1 层耳鸣，不再追加攻击伤害。
    /// </summary>
    internal static async Task RunCry(CeremonialBeast beast, IReadOnlyList<Creature> targets)
    {
        var assigned = CycleDifficulty(ScheduleOf(beast).CryCycles++, 0);
        var upcoming = ResolveUpcoming(BeastCryPatternId, assigned);
        if (upcoming == 1)
        {
            DanmakuCeremonialBeastCryPattern.PrepareBellOpening();
        }
        else
        {
            // 出场动画会先画不透明内底。鹿要在那之前就钉在框上面，而且一直钉着。
            DanmakuCeremonialBeastRig.Prelift(
                beast,
                DanmakuCeremonialBeastCryPattern.BeastDrawZ,
                sustainAbove: true);
        }

        DanmakuSoulColorOverride.TrySet(DanmakuSoulColor.Orange);
        try
        {
            await DanmakuPhase.RunAsync(() => RunAssigned(beast, BeastCryPatternId, assigned, BeastCryStarDamage));
        }
        finally
        {
            // Pattern AdoptOrCreate+Restore owns the lifted rig; discard only if pattern never claimed it.
            DanmakuCeremonialBeastRig.DiscardPending();
            DanmakuOrangeSoulGameplay.EndFreeFlight();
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
    /// 跑排好的那一档。必须在 <see cref="DanmakuPhase"/> 进入之后调用，那时 <c>dm</c> 已从 pending 移交。
    /// 有覆盖就原样执行；没有就跑 <paramref name="assigned"/>，没登记的档落到下面最近的已登记档。
    /// </summary>
    private static Task RunAssigned(CeremonialBeast beast, int patternId, int assigned, int damage)
    {
        if (DanmakuDebugOverride.TryTakeConsumed(out var overrideId, out var overrideDifficulty))
        {
            var runner = DanmakuPatternResolver.ResolveRunner(overrideId, overrideDifficulty);
            return runner(beast, damage);
        }

        var effective = DanmakuPatternResolver.ComputeEffectiveDifficulty(patternId, assigned);
        return DanmakuPatternResolver.ResolveRunner(patternId, effective)(beast, damage);
    }

    private static void PrepareOpening(CeremonialBeast beast, int assigned)
    {
        var difficulty = ResolveUpcoming(PlowPatternId, assigned);
        // 出场动画会先画出不透明内底。鹿要在那之前就在框上面。
        if (difficulty >= 0)
            DanmakuCeremonialBeastPlowPattern.PreliftBeast(beast, difficulty);

        if (difficulty == 0)
            DanmakuCeremonialBeastPlowPattern.RequestOpeningBox(beast.Creature);
        else if (difficulty >= 1)
            DanmakuSoulColorOverride.TrySet(DanmakuSoulColor.Orange);
    }

    /// <summary>
    /// 这一招开框前要按哪一档预备。dm 覆盖还没移交，所以看 pending。
    /// 覆盖的是别的 pattern 时返回 -1，什么都不预备。
    /// </summary>
    private static int ResolveUpcoming(int patternId, int assigned)
    {
        if (DanmakuDebugOverride.TryPeekPending(out var id, out var difficulty))
            return id == patternId ? difficulty : -1;

        return DanmakuPatternResolver.ComputeEffectiveDifficulty(patternId, assigned);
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
            CeremonialBeastDanmakuMoves.StompDamage,
            slot: 1);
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
            CeremonialBeastDanmakuMoves.CrushDamage,
            slot: 2);
        return false;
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

        // 耳鸣 + 字面 12。DebuffIntent 没有力量类型参数；1 层 RingingPower 在 RunCry 结算，这里不再叠第二下 12。
        SetIntentsMethod.Invoke(
            cry,
            [new AbstractIntent[]
            {
                new DebuffIntent(),
                new SingleAttackIntent(CeremonialBeastDanmakuMoves.BeastCryStarDamage),
            }]);
    }
}