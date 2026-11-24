using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace BBT_STR.Patches;

/// <summary>放弃、返回菜单及再战前注销阶段和雾菇会话。</summary>
[HarmonyPatch(typeof(RunManager), nameof(RunManager.CleanUp))]
internal static class FogmogCancelSessionsOnCleanupPatch
{
    [HarmonyPrefix]
    private static void Prefix()
    {
        DanmakuPhase.CancelCurrentCombat();
        DanmakuFogmogHitSession.CancelCurrentCombat();
    }
}

/// <summary>原版雾菇的指定回合接入；仅意图伤害来自当前招式。</summary>
internal static class FogmogDanmakuMoves
{
    internal const int SmashDamage = 8;
    internal const int HeadbuttDamage = 14;

    internal static async Task RunAttack(Fogmog fogmog, bool smash)
    {
        var combat = fogmog.CombatState;
        var damage = smash ? SmashDamage : HeadbuttDamage;
        if (!await TryRunSlot(fogmog, damage))
        {
            // 尚未实现的档位保留普通招式，
            // 既不向下钳制，也不拿已实现的 27 档位顶替未完成的设计。
            await DamageCmd.Attack(damage)
                .FromMonster(fogmog)
                .WithAttackerAnim("Attack", 0.35f)
                .Execute(null);
        }

        if (smash && fogmog.Creature.IsAlive && CombatManager.Instance is { IsInProgress: true }
            && ReferenceEquals(CombatManager.Instance.DebugOnlyGetState(), combat))
        {
            await PowerCmd.Apply<StrengthPower>(new ThrowingPlayerChoiceContext(),
                fogmog.Creature, 1m, fogmog.Creature, null);
            DanmakuStrengthenCounter.Increment();
        }
    }

    internal static async Task AfterSummon(Task original, Fogmog fogmog)
    {
        // 26 待设计，召唤的内外场时机未定。本任务保留完整原版召唤及幻象被动，
        // 召唤结束后处理首个指定槽 27,0，播放眼睛激光变魂特写。
        await original;
        await TryRunSlot(fogmog, 0);
    }

    private static async Task<bool> TryRunSlot(Fogmog fogmog, int damage)
    {
        var slot = DanmakuFogmogSchedule.TakeNext(fogmog);
        if (!DanmakuPatternRegistry.TryGetRunner(slot.Id, slot.Difficulty, out _)
            && !DanmakuDebugOverride.HasPending)
        {
            MainFile.Logger.Info($"雾菇指定回合缺口：({slot.Id}, {slot.Difficulty}) 尚未实现，保留原版招式结算。");
            return false;
        }

        if (!DanmakuDebugOverride.HasPending && slot.Id is 27 or 28)
            DanmakuSoulColorOverride.TrySet(slot == (27, 0) ? DanmakuSoulColor.Red : DanmakuSoulColor.Green);

        await DanmakuPhase.RunAsync(async () =>
        {
            var id = slot.Id;
            var difficulty = slot.Difficulty;
            if (DanmakuDebugOverride.TryTakeConsumed(out var overrideId, out var overrideDifficulty))
                (id, difficulty) = (overrideId, overrideDifficulty);

            await DanmakuPatternResolver.ResolveRunner(id, difficulty)(fogmog, damage);
        });
        return true;
    }
}

[HarmonyPatch(typeof(Fogmog), "SwipeMove")]
internal static class FogmogSmashDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(Fogmog __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;
        __result = FogmogDanmakuMoves.RunAttack(__instance, smash: true);
        return false;
    }
}

[HarmonyPatch(typeof(Fogmog), "HeadbuttMove")]
internal static class FogmogHeadbuttDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(Fogmog __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;
        __result = FogmogDanmakuMoves.RunAttack(__instance, smash: false);
        return false;
    }
}

[HarmonyPatch(typeof(Fogmog), "IllusionMove")]
internal static class FogmogSummonSchedulePatch
{
    [HarmonyPostfix]
    private static void Postfix(Fogmog __instance, ref Task __result)
    {
        if (DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            __result = FogmogDanmakuMoves.AfterSummon(__result, __instance);
    }
}

[HarmonyPatch(typeof(Fogmog), "SwipeDamage", MethodType.Getter)]
internal static class FogmogSmashDamagePatch
{
    [HarmonyPostfix]
    private static void Postfix(ref int __result) => __result = FogmogDanmakuMoves.SmashDamage;
}

[HarmonyPatch(typeof(Fogmog), "HeadbuttDamage", MethodType.Getter)]
internal static class FogmogHeadbuttDamagePatch
{
    [HarmonyPostfix]
    private static void Postfix(ref int __result) => __result = FogmogDanmakuMoves.HeadbuttDamage;
}

/// <summary>沿用原版循环及召唤、攻势加增益意图。眼睛只展示未知意图，不独立开场。</summary>
[HarmonyPatch(typeof(EyeWithTeeth), "GenerateMoveStateMachine")]
internal static class FogmogEyeIntentPatch
{
    [HarmonyPostfix]
    private static void Postfix(ref MonsterMoveStateMachine __result)
    {
        if (__result.States.TryGetValue("DISTRACT_MOVE", out var state) && state is MoveState move)
        {
            var setter = typeof(MoveState).GetProperty(nameof(MoveState.Intents))!
                .GetSetMethod(nonPublic: true)!;
            setter.Invoke(move, [new AbstractIntent[] { new UnknownIntent() }]);
        }
    }
}

[HarmonyPatch(typeof(EyeWithTeeth), "DistractMove")]
internal static class FogmogEyeDistractPatch
{
    [HarmonyPrefix]
    private static bool Prefix(EyeWithTeeth __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;
        // 文档未指定牵制的卡牌效果；眼睛的弹幕表现已包含在 27/28 中。
        __result = Task.CompletedTask;
        return false;
    }
}

/// <summary>写入真实显示状态，不依赖可能被内联的自动属性 getter。</summary>
[HarmonyPatch(typeof(EyeWithTeeth), nameof(EyeWithTeeth.AfterAddedToRoom))]
internal static class FogmogEyeHealthDisplayPatch
{
    [HarmonyPrefix]
    private static void Prefix(EyeWithTeeth __instance) =>
        __instance.Creature.HpDisplay = HpDisplay.InfiniteWithoutNumbers;
}

// 已生成的眼睛及复活后的血条刷新也必须使用同一真实状态。
[HarmonyPatch(typeof(NHealthBar), "RefreshText")]
internal static class FogmogEyeRefreshHealthDisplayPatch
{
    [HarmonyPrefix]
    private static void Prefix(Creature ____creature)
    {
        if (____creature is { IsAlive: true, Monster: EyeWithTeeth })
            ____creature.HpDisplay = HpDisplay.InfiniteWithoutNumbers;
    }
}

/// <summary>
/// 无限 HP 不消耗有限的底层数值。只拦截眼睛受到的伤害，不拦截 Kill、死亡或复活；
/// 原版仆从清场仍可杀死眼睛，幻象的死亡后下回合复活流程也保持原样。
/// </summary>
[HarmonyPatch(typeof(Creature), nameof(Creature.LoseHpInternal))]
internal static class FogmogEyeInfiniteHpPatch
{
    [HarmonyPrefix]
    private static void Prefix(Creature __instance, ref decimal amount)
    {
        if (__instance.Monster is EyeWithTeeth eye
            && DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(eye))
            amount = 0m;
    }
}
