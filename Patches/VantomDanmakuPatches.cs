using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using HarmonyLib;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.TestSupport;

namespace BBT_STR.Patches;

/// <summary>
/// 墨影幻灵弹幕化：墨迹 <c>id=58</c>、长枪 <c>id=59</c>、肢解 <c>id=60</c>。
/// 墨迹 5、长枪 5+7、肢解 11；伤口改为受击 +1，意图显示 <c>?</c>。肢解 <c>d=0/1/2</c>。
/// </summary>
internal static class VantomDanmakuMoves
{
    internal const int InkBlotDanmakuPatternId = 58;

    internal const int InkyLanceDanmakuPatternId = 59;

    internal const int DismemberDanmakuPatternId = 60;

    internal const int InkBlotDamage = 5;

    internal const int InkyLanceDamage = 7;

    internal const int DismemberDamage = 11;

    internal static async Task RunInkBlot(Vantom vantom, IReadOnlyList<Creature> targets)
    {
        DanmakuVantomInkArena.RequestArena(vantom.Creature);
        await DanmakuPhase.RunAsync(() => InkBlotAsync(vantom, targets));
        await PlayInkBlotChargeUpAsync(vantom);
    }

    private static Task InkBlotAsync(Vantom vantom, IReadOnlyList<Creature> targets)
    {
        _ = targets;
        return DanmakuPatternResolver.RunForMoveAsync(vantom, InkBlotDanmakuPatternId, InkBlotDamage);
    }

    /// <summary>原版墨迹后的蓄力轨 / 音乐推进，弹场结束后再播。</summary>
    private static async Task PlayInkBlotChargeUpAsync(Vantom vantom)
    {
        if (!TestMode.IsOff || !vantom.Creature.IsAlive)
            return;

        await Cmd.CustomScaledWait(1f, 1f);
        if (!vantom.Creature.IsAlive)
            return;

        NRunMusicController.Instance?.UpdateMusicParameter("vantom_progress", 1f);
        SfxCmd.Play("event:/sfx/enemy/enemy_attacks/vantom/vantom_extend_2");
        await CreatureCmd.TriggerAnim(vantom.Creature, "CHARGE_UP", 0.15f);
        var animationState = NCombatRoom.Instance?.GetCreatureNode(vantom.Creature)?.SpineAnimation.GetAnimationState();
        animationState?.SetAnimation("_tracks/charge_up_2", loop: false, 1);
        animationState?.AddAnimation("_tracks/charged_2", 0f, loop: true, 1);
    }

    /// <summary>长枪弹幕化：横切框后刺 3 次；弹场结束后再播原版蓄力轨。</summary>
    internal static async Task RunInkyLance(Vantom vantom, IReadOnlyList<Creature> targets)
    {
        _ = targets;
        await DanmakuPhase.RunAsync(() => InkyLanceAsync(vantom, targets));
        await PlayInkyLanceChargeUpAsync(vantom);
    }

    private static Task InkyLanceAsync(Vantom vantom, IReadOnlyList<Creature> targets)
    {
        _ = targets;
        return DanmakuPatternResolver.RunForMoveAsync(vantom, InkyLanceDanmakuPatternId, InkyLanceDamage);
    }

    private static async Task PlayInkyLanceChargeUpAsync(Vantom vantom)
    {
        if (!TestMode.IsOff || !vantom.Creature.IsAlive)
            return;

        NRunMusicController.Instance?.UpdateMusicParameter("vantom_progress", 2f);
        await Cmd.CustomScaledWait(1f, 1f);
        if (!vantom.Creature.IsAlive)
            return;

        SfxCmd.Play("event:/sfx/enemy/enemy_attacks/vantom/vantom_extend_2");
        var animationState = NCombatRoom.Instance?.GetCreatureNode(vantom.Creature)?.SpineAnimation.GetAnimationState();
        animationState?.SetAnimation("_tracks/charge_up_3", loop: false, 1);
        animationState?.AddAnimation("_tracks/charged_3", 0f, loop: true, 1);
        await CreatureCmd.TriggerAnim(vantom.Creature, "CHARGE_UP", 0.15f);
        DanmakuVantomScytheAim.PinToArenaX(vantom.Creature);
    }

    /// <summary>肢解弹幕化：竖切分框；伤口在斩击 / 墨点命中时加入弃牌堆。</summary>
    internal static Task RunDismember(Vantom vantom, IReadOnlyList<Creature> targets)
    {
        _ = targets;
        return DanmakuPhase.RunAsync(() => DismemberAsync(vantom, targets));
    }

    private static Task DismemberAsync(Vantom vantom, IReadOnlyList<Creature> targets)
    {
        _ = targets;
        return DanmakuPatternResolver.RunForMoveAsync(vantom, DismemberDanmakuPatternId, DismemberDamage);
    }
}

[HarmonyPatch(typeof(Vantom), "InkBlotMove")]
internal static class VantomInkBlotDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(Vantom __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = VantomDanmakuMoves.RunInkBlot(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(Vantom), "InkBlotDamage", MethodType.Getter)]
internal static class VantomInkBlotDamagePatch
{
    [HarmonyPostfix]
    private static void Postfix(ref int __result) => __result = VantomDanmakuMoves.InkBlotDamage;
}

[HarmonyPatch(typeof(Vantom), "InkyLanceDamage", MethodType.Getter)]
internal static class VantomInkyLanceDamagePatch
{
    [HarmonyPostfix]
    private static void Postfix(ref int __result) => __result = VantomDanmakuMoves.InkyLanceDamage;
}

[HarmonyPatch(typeof(Vantom), "DismemberDamage", MethodType.Getter)]
internal static class VantomDismemberDamagePatch
{
    [HarmonyPostfix]
    private static void Postfix(ref int __result) => __result = VantomDanmakuMoves.DismemberDamage;
}

[HarmonyPatch(typeof(Vantom), "GenerateMoveStateMachine")]
internal static class VantomIntentDisplayPatch
{
    private static readonly MethodInfo SetIntentsMethod =
        typeof(MoveState).GetProperty(nameof(MoveState.Intents))?.GetSetMethod(nonPublic: true)
        ?? throw new InvalidOperationException("MoveState.Intents setter is missing.");

    [HarmonyPostfix]
    private static void Postfix(ref MonsterMoveStateMachine __result)
    {
        var machine = __result;
        SetIntents("INK_BLOT_MOVE", new SingleAttackIntent(VantomDanmakuMoves.InkBlotDamage));
        SetIntents(
            "INKY_LANCE_MOVE",
            new SingleAttackIntent(DanmakuVantomLancePattern.TrailInkDamage),
            new SingleAttackIntent(VantomDanmakuMoves.InkyLanceDamage));
        SetIntents(
            "DISMEMBER_MOVE",
            new SingleAttackIntent(VantomDanmakuMoves.DismemberDamage),
            new UnknownCountStatusIntent());

        void SetIntents(string moveId, params AbstractIntent[] intents)
        {
            if (machine.States.TryGetValue(moveId, out var state) && state is MoveState move)
                SetIntentsMethod.Invoke(move, [intents]);
        }
    }
}

[HarmonyPatch(typeof(Vantom), "InkyLanceMove")]
internal static class VantomInkyLanceDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(Vantom __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = VantomDanmakuMoves.RunInkyLance(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(Vantom), "DismemberMove")]
internal static class VantomDismemberDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(Vantom __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = VantomDanmakuMoves.RunDismember(__instance, targets);
        return false;
    }
}

/// <summary>准备为强化意图：原版力量 / 蓄力照常结算，完成后全局 <c>d+1</c>，本身不进弹场。</summary>
[HarmonyPatch(typeof(Vantom), "PrepareMove")]
internal static class VantomPrepareStrengthenPatch
{
    [HarmonyPostfix]
    private static void Postfix(ref Task __result) =>
        __result = IncrementAfterPrepareAsync(__result);

    private static async Task IncrementAfterPrepareAsync(Task original)
    {
        await original;
        DanmakuStrengthenCounter.Increment();
    }
}

[HarmonyPatch(typeof(Vantom), nameof(Vantom.AfterDeath))]
internal static class VantomDeathMergePatch
{
    [HarmonyPostfix]
    private static void Postfix(Vantom __instance, Creature creature, bool wasRemovalPrevented, ref Task __result)
    {
        if (wasRemovalPrevented || creature != __instance.Creature || !creature.IsDead)
            return;

        var merge = DanmakuArenaHost.Arena?.VantomDeathMerge;
        if (merge?.Boss == creature)
            __result = Task.WhenAll(__result, merge.PlayAsync());
    }
}
