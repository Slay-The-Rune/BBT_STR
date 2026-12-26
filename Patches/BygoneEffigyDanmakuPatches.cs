using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.TestSupport;

namespace BBT_STR.Patches;

/// <summary>原版 <see cref="BygoneEffigy"/> 弹幕化：沉睡 / 苏醒 <c>id=51</c>；斩击 <c>id=52</c>。</summary>
internal static class BygoneEffigyDanmakuMoves
{
    internal const int SleepDanmakuPatternId = 51;

    internal const int SlashDanmakuPatternId = 52;

    internal static int GetSlashDamage() => 8;

    internal static Task RunInitialSleepMove(BygoneEffigy effigy, IReadOnlyList<Creature> targets) =>
        DanmakuPhase.RunAsync(() => SleepMoveAsync(effigy, playOpeningLine: true));

    internal static Task RunSleepMove(BygoneEffigy effigy, IReadOnlyList<Creature> targets) =>
        DanmakuPhase.RunAsync(() => SleepMoveAsync(effigy, playOpeningLine: false));

    internal static Task RunWakeMove(BygoneEffigy effigy, IReadOnlyList<Creature> targets) =>
        DanmakuPhase.RunAsync(() => WakeMoveAsync(effigy, targets));

    internal static Task RunSlashMove(BygoneEffigy effigy, IReadOnlyList<Creature> targets) =>
        DanmakuPhase.RunAsync(() => SlashMoveAsync(effigy, targets));

    private static async Task SleepMoveAsync(BygoneEffigy effigy, bool playOpeningLine)
    {
        if (playOpeningLine)
        {
            LocString line = MonsterModel.L10NMonsterLookup("BYGONE_EFFIGY.moves.SLEEP.speakLine1");
            ThinkCmd.Play(line, effigy.Creature);
        }

        await DanmakuPatternResolver.RunForMoveAsync(effigy, SleepDanmakuPatternId, damagePerBullet: 0);
    }

    private static async Task WakeMoveAsync(BygoneEffigy effigy, IReadOnlyList<Creature> targets)
    {
        _ = targets;

        if (TestMode.IsOff)
            NRunMusicController.Instance?.TriggerEliteSecondPhase();

        await PowerCmd.Apply<StrengthPower>(
            new ThrowingPlayerChoiceContext(),
            effigy.Creature,
            10m,
            effigy.Creature,
            null);

        LocString line = MonsterModel.L10NMonsterLookup("BYGONE_EFFIGY.moves.SLEEP.speakLine2");
        TalkCmd.Play(line, effigy.Creature, VfxColor.DarkGray, VfxDuration.Long);

        await DanmakuBygoneEffigySleepPattern.RunWakeAsync(effigy, damagePerBullet: 0);
        // 本遭遇不推进全局强化 d；斩击档位由 DanmakuBygoneEffigySlashSchedule 指定。
    }

    private static async Task SlashMoveAsync(BygoneEffigy effigy, IReadOnlyList<Creature> targets)
    {
        _ = targets;
        // 保留原来的开场节拍，攻击动作由每次实际出刀触发。
        await Cmd.CustomScaledWait(0.05f, 0.1f);

        if (DanmakuDebugOverride.TryTakeConsumed(out var overrideId, out var overrideDifficulty))
        {
            var overrideRunner = DanmakuPatternResolver.ResolveRunner(overrideId, overrideDifficulty);
            await overrideRunner(effigy, GetSlashDamage());
            return;
        }

        var difficulty = DanmakuBygoneEffigySlashSchedule.TakeNextDifficulty();
        var runner = DanmakuPatternResolver.ResolveRunner(SlashDanmakuPatternId, difficulty);
        await runner(effigy, GetSlashDamage());
    }
}

[HarmonyPatch(typeof(BygoneEffigy), "InitialSleepMove")]
internal static class BygoneEffigyInitialSleepMoveDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(BygoneEffigy __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = BygoneEffigyDanmakuMoves.RunInitialSleepMove(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(BygoneEffigy), "SleepMove")]
internal static class BygoneEffigySleepMoveDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(BygoneEffigy __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = BygoneEffigyDanmakuMoves.RunSleepMove(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(BygoneEffigy), "WakeMove")]
internal static class BygoneEffigyWakeMoveDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(BygoneEffigy __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = BygoneEffigyDanmakuMoves.RunWakeMove(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(BygoneEffigy), "SlashMove")]
internal static class BygoneEffigySlashMoveDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(BygoneEffigy __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = BygoneEffigyDanmakuMoves.RunSlashMove(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(BygoneEffigy), "GenerateMoveStateMachine")]
internal static class BygoneEffigyIntentDisplayPatch
{
    private static readonly MethodInfo SetIntentsMethod =
        typeof(MoveState).GetProperty(nameof(MoveState.Intents))?.GetSetMethod(nonPublic: true)
        ?? throw new InvalidOperationException("MoveState.Intents setter is missing.");

    [HarmonyPostfix]
    private static void Postfix(ref MonsterMoveStateMachine __result)
    {
        if (__result.States.TryGetValue("SLASHES_MOVE", out var slashState) && slashState is MoveState slashMove)
            SetIntentsMethod.Invoke(slashMove, [new AbstractIntent[] { new SingleAttackIntent(BygoneEffigyDanmakuMoves.GetSlashDamage()) }]);
    }
}
