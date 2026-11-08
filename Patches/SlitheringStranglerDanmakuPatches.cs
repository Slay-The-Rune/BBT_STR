using System.Collections.Generic;
using System.Reflection;
using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.MonsterMoves;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.ValueProps;

namespace BBT_STR.Patches;

/// <summary>
/// 蛇行扼杀者弹幕化。规格 tip <c>3769a39b741a317559859b104e7100a2eeb189e7</c>。
/// 只替换缠身、重击、甩动的演出。行动顺序见 <see cref="SlitheringStranglerMoveChainPatch"/>。
/// </summary>
internal static class SlitheringStranglerDanmakuMoves
{
    internal static void Apply(Harmony harmony)
    {
        Prefix(harmony, ["ConstrictMove"], nameof(ConstrictPrefix));
        Prefix(harmony, ["ThwackMove", "TwackMove", "HeavyMove"], nameof(ThwackPrefix));
        Prefix(harmony, ["LashMove", "TailMove", "WhipMove"], nameof(LashPrefix));
    }

    private static bool ConstrictPrefix(SlitheringStrangler __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        _ = targets;
        __result = RunAttack(() =>
            DanmakuPatternResolver.RunForMoveAsync(
                __instance,
                DanmakuSlitheringStranglerConstrictPattern.PatternId,
                0));
        return false;
    }

    private static bool ThwackPrefix(SlitheringStrangler __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        _ = targets;
        var damage = ReadInt(
            __instance,
            ["ThwackDamage", "TwackDamage", "HeavyDamage"],
            AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 8, 7));
        var block = ReadInt(
            __instance,
            ["ThwackBlock", "TwackBlock", "BlockGain"],
            DanmakuSlitheringStrangler.ThwackBlockFallback);
        __result = DanmakuPhase.RunThenSettleAsync(
            async () =>
            {
                using var attack = DanmakuSlitheringStrangler.BeginAttack();
                await DanmakuPatternResolver.RunForMoveAsync(
                    __instance,
                    DanmakuSlitheringStranglerThwackPattern.PatternId,
                    damage);
            },
            async () =>
            {
                if (!__instance.Creature.IsDead)
                    await CreatureCmd.GainBlock(__instance.Creature, block, ValueProp.Move, null);
            });
        return false;
    }

    private static bool LashPrefix(SlitheringStrangler __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        _ = targets;
        var damage = ReadInt(
            __instance,
            ["LashDamage", "TailDamage", "WhipDamage"],
            AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 13, 12));
        DanmakuArenaHost.RequestOuterSize(DanmakuSlitheringStranglerLashPattern.OuterSize);
        __result = RunAttack(() =>
            DanmakuPatternResolver.RunForMoveAsync(
                __instance,
                DanmakuSlitheringStranglerLashPattern.PatternId,
                damage));
        return false;
    }

    /// <summary>整段招式算「正在攻击」，中史莱姆据此把射击打到这里结束。</summary>
    private static Task RunAttack(Func<Task> body) =>
        DanmakuPhase.RunAsync(async () =>
        {
            using var attack = DanmakuSlitheringStrangler.BeginAttack();
            await body();
        });

    private static int ReadInt(SlitheringStrangler monster, IReadOnlyList<string> names, int fallback)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var type = monster.GetType();
        foreach (var name in names)
        {
            var property = type.GetProperty(name, flags);
            if (property?.GetValue(monster) is int propertyValue)
                return propertyValue;

            var field = type.GetField(name, flags);
            if (field?.GetValue(monster) is int fieldValue)
                return fieldValue;

            var method = type.GetMethod(name, flags, binder: null, Type.EmptyTypes, modifiers: null);
            if (method?.Invoke(monster, null) is int methodValue)
                return methodValue;
        }

        return fallback;
    }

    private static void Prefix(Harmony harmony, string[] names, string patchName)
    {
        var target = Find(names);
        if (target == null)
        {
            MainFile.Logger.Error($"蛇行扼杀者未找到招式：{string.Join("/", names)}");
            return;
        }

        harmony.Patch(target, prefix: new HarmonyMethod(typeof(SlitheringStranglerDanmakuMoves), patchName));
        MainFile.Logger.Info($"蛇行扼杀者已挂钩 {target.Name}");
    }

    private static MethodInfo? Find(IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            var method = AccessTools.Method(typeof(SlitheringStrangler), name);
            if (method != null)
                return method;
        }

        return null;
    }
}

/// <summary>
/// 行动循环：缠身 → 重击 → 甩动 → 缠身 → 重击或甩动 → 回到开头的缠身。
/// 同一招式要两份状态，因为固定的重击后面是甩动，随机的重击后面是缠身。
/// </summary>
[HarmonyPatch(typeof(SlitheringStrangler), "GenerateMoveStateMachine")]
internal static class SlitheringStranglerMoveChainPatch
{
    private static readonly FieldInfo PerformField =
        typeof(MoveState).GetField("_onPerform", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new InvalidOperationException("MoveState._onPerform is missing.");

    [HarmonyPostfix]
    private static void Postfix(ref MonsterMoveStateMachine __result)
    {
        if (__result.States.GetValueOrDefault("CONSTRICT") is not MoveState constrict
            || __result.States.GetValueOrDefault("THWACK") is not MoveState thwack
            || __result.States.GetValueOrDefault("LASH") is not MoveState lash)
        {
            MainFile.Logger.Warn("蛇行扼杀者行动循环：没找到 CONSTRICT/THWACK/LASH，保持原版顺序。");
            return;
        }

        var constrictPerform = PerformOf(constrict);
        var thwackPerform = PerformOf(thwack);
        var lashPerform = PerformOf(lash);
        var constrictOpen = new MoveState("CONSTRICT", constrictPerform, CopyIntents(constrict));
        var thwackFixed = new MoveState("THWACK", thwackPerform, CopyIntents(thwack));
        var lashFixed = new MoveState("LASH", lashPerform, CopyIntents(lash));
        var constrictMid = new MoveState("CONSTRICT_MID", constrictPerform, CopyIntents(constrict));
        var thwackRand = new MoveState("THWACK_RAND", thwackPerform, CopyIntents(thwack));
        var lashRand = new MoveState("LASH_RAND", lashPerform, CopyIntents(lash));
        var branch = new RandomBranchState("RAND");

        constrictOpen.FollowUpState = thwackFixed;
        thwackFixed.FollowUpState = lashFixed;
        lashFixed.FollowUpState = constrictMid;
        constrictMid.FollowUpState = branch;
        branch.AddBranch(thwackRand, MoveRepeatType.CanRepeatForever);
        branch.AddBranch(lashRand, MoveRepeatType.CanRepeatForever);
        thwackRand.FollowUpState = constrictOpen;
        lashRand.FollowUpState = constrictOpen;

        __result = new MonsterMoveStateMachine(
            [branch, constrictOpen, thwackFixed, lashFixed, constrictMid, thwackRand, lashRand],
            constrictOpen);
    }

    private static Func<IReadOnlyList<Creature>, Task> PerformOf(MoveState move) =>
        (Func<IReadOnlyList<Creature>, Task>)PerformField.GetValue(move)!;

    private static AbstractIntent[] CopyIntents(MoveState move)
    {
        var intents = move.Intents;
        var copy = new AbstractIntent[intents.Count];
        for (var i = 0; i < intents.Count; i++)
            copy[i] = intents[i];
        return copy;
    }
}
