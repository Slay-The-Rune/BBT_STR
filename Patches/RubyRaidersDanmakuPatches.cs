using System.Collections.Generic;
using System.Reflection;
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
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.ValueProps;

namespace BBT_STR.Patches;

/// <summary>
/// 红宝石劫掠者弹幕化。挥舞 36、大力挥舞 37、致命射击 38、殴打 39、装填 40、射击 41、追踪 42、放狗 43。
/// 怒吼保持原版（自身 +3 力量），结算后全局 <c>d+1</c>。
/// </summary>
internal static class RubyRaidersDanmakuMoves
{
    internal const int SwingPatternId = DanmakuRubyAxeSwingPattern.PatternId;

    internal const int BigSwingPatternId = DanmakuRubyAxeBigSwingPattern.PatternId;

    internal const int KillshotPatternId = DanmakuRubyAssassinPattern.PatternId;

    internal const int BeatPatternId = DanmakuRubyBruteBeatPattern.PatternId;

    internal const int ReloadPatternId = DanmakuRubyCrossbowReloadPattern.PatternId;

    internal const int FirePatternId = DanmakuRubyCrossbowFirePattern.PatternId;

    internal const int TrackPatternId = DanmakuRubyTrackerTrackPattern.PatternId;

    internal const int HoundsPatternId = DanmakuRubyTrackerHoundsPattern.PatternId;

    private const string ReloadSfx =
        "event:/sfx/enemy/enemy_attacks/crossbow_ruby_raider/crossbow_ruby_raider_reload";

    internal static int GetSwingDamage() =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 6, 5);

    internal static int GetSwingBlock() =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 6, 5);

    internal static int GetBigSwingDamage() =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 13, 12);

    /// <summary>0.104 起刺客为 10（致命 11）。意图也改成这个数，避免旧档 12 和弹幕不一致。</summary>
    internal static int GetKillshotDamage() =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 11, 10);

    internal static int GetBeatDamage() =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 8, 7);

    internal static int GetReloadBlock() => 3;

    internal static int GetFireDamage() =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 16, 14);

    internal static int GetHoundsDamage() => 1;

    internal static Task RunSwing(AxeRubyRaider raider, IReadOnlyList<Creature> targets) =>
        DanmakuPhase.RunAsync(() => SwingAsync(raider, targets));

    internal static Task RunBigSwing(AxeRubyRaider raider, IReadOnlyList<Creature> targets) =>
        DanmakuPhase.RunAsync(() => BigSwingAsync(raider, targets));

    internal static Task RunKillshot(AssassinRubyRaider raider, IReadOnlyList<Creature> targets) =>
        DanmakuPhase.RunAsync(() => KillshotAsync(raider, targets));

    internal static Task RunBeat(BruteRubyRaider raider, IReadOnlyList<Creature> targets) =>
        DanmakuPhase.RunAsync(() => BeatAsync(raider, targets));

    internal static Task RunReload(CrossbowRubyRaider raider, IReadOnlyList<Creature> targets) =>
        DanmakuPhase.RunAsync(() => ReloadAsync(raider, targets));

    internal static Task RunFire(CrossbowRubyRaider raider, IReadOnlyList<Creature> targets) =>
        DanmakuPhase.RunAsync(() => FireAsync(raider, targets));

    internal static Task RunTrack(TrackerRubyRaider raider, IReadOnlyList<Creature> targets) =>
        DanmakuPhase.RunAsync(() => TrackAsync(raider, targets));

    internal static Task RunHounds(TrackerRubyRaider raider, IReadOnlyList<Creature> targets) =>
        DanmakuPhase.RunAsync(() => HoundsAsync(raider, targets));

    private static async Task SwingAsync(AxeRubyRaider raider, IReadOnlyList<Creature> targets)
    {
        _ = targets;
        await CreatureCmd.TriggerAnim(raider.Creature, "Attack", 0.2f);
        DanmakuRubyAxeSwingPattern.ResetBlockMultiplier();
        await DanmakuPatternResolver.RunForMoveAsync(raider, SwingPatternId, GetSwingDamage());
        if (raider.Creature.IsDead)
            return;

        var block = MathfBlock(GetSwingBlock() * DanmakuRubyAxeSwingPattern.BlockMultiplier);
        if (block > 0)
            await CreatureCmd.GainBlock(raider.Creature, block, ValueProp.Move, null);
    }

    private static async Task BigSwingAsync(AxeRubyRaider raider, IReadOnlyList<Creature> targets)
    {
        _ = targets;
        await CreatureCmd.TriggerAnim(raider.Creature, "Attack", 0.25f);
        await DanmakuPatternResolver.RunForMoveAsync(raider, BigSwingPatternId, GetBigSwingDamage());
    }

    private static async Task KillshotAsync(AssassinRubyRaider raider, IReadOnlyList<Creature> targets)
    {
        _ = targets;
        await CreatureCmd.TriggerAnim(raider.Creature, "Attack", 0.2f);
        await DanmakuPatternResolver.RunForMoveAsync(raider, KillshotPatternId, GetKillshotDamage());
    }

    private static async Task BeatAsync(BruteRubyRaider raider, IReadOnlyList<Creature> targets)
    {
        _ = targets;
        await CreatureCmd.TriggerAnim(raider.Creature, "Attack", 0.2f);
        await DanmakuPatternResolver.RunForMoveAsync(raider, BeatPatternId, GetBeatDamage());
    }

    private static async Task ReloadAsync(CrossbowRubyRaider raider, IReadOnlyList<Creature> targets)
    {
        _ = targets;
        SfxCmd.Play(ReloadSfx);
        await CreatureCmd.TriggerAnim(raider.Creature, "Reload", 0.25f);
        await DanmakuPatternResolver.RunForMoveAsync(raider, ReloadPatternId, damagePerBullet: 0);
        if (raider.Creature.IsDead)
            return;

        await CreatureCmd.GainBlock(raider.Creature, GetReloadBlock(), ValueProp.Move, null);
        SetCrossbowReloaded(raider, true);
    }

    private static async Task FireAsync(CrossbowRubyRaider raider, IReadOnlyList<Creature> targets)
    {
        _ = targets;
        await CreatureCmd.TriggerAnim(raider.Creature, "Attack", 0.15f);
        await DanmakuPatternResolver.RunForMoveAsync(raider, FirePatternId, GetFireDamage());
        if (!raider.Creature.IsDead)
            SetCrossbowReloaded(raider, false);
    }

    private static async Task TrackAsync(TrackerRubyRaider raider, IReadOnlyList<Creature> targets)
    {
        await CreatureCmd.TriggerAnim(raider.Creature, "Attack", 0.2f);
        DanmakuRubyTrackerTrackPattern.ResetFrail();
        await DanmakuPatternResolver.RunForMoveAsync(raider, TrackPatternId, damagePerBullet: 0);
        var stacks = DanmakuRubyTrackerTrackPattern.FrailStacks;
        if (stacks <= 0 || raider.Creature.IsDead)
            return;

        foreach (var target in targets)
        {
            if (target.IsDead)
                continue;

            await PowerCmd.Apply<FrailPower>(
                new ThrowingPlayerChoiceContext(),
                target,
                (decimal)stacks,
                raider.Creature,
                null);
        }
    }

    private static async Task HoundsAsync(TrackerRubyRaider raider, IReadOnlyList<Creature> targets)
    {
        _ = targets;
        await CreatureCmd.TriggerAnim(raider.Creature, "Attack", 0.2f);
        await DanmakuPatternResolver.RunForMoveAsync(raider, HoundsPatternId, GetHoundsDamage());
    }

    private static int MathfBlock(float value) =>
        Godot.Mathf.RoundToInt(value);

    private static void SetCrossbowReloaded(CrossbowRubyRaider raider, bool loaded)
    {
        try
        {
            var property = AccessTools.Property(typeof(CrossbowRubyRaider), "IsCrossbowReloaded");
            if (property?.SetMethod != null)
            {
                property.SetValue(raider, loaded);
                return;
            }
        }
        catch (Exception ex)
        {
            MainFile.Logger.Info($"Crossbow reloaded property set failed: {ex.Message}");
        }

        AccessTools.Field(typeof(CrossbowRubyRaider), "_isCrossbowReloaded")?.SetValue(raider, loaded);
    }
}

[HarmonyPatch(typeof(AxeRubyRaider), "SwingMove")]
internal static class AxeRubyRaiderSwingDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(AxeRubyRaider __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = RubyRaidersDanmakuMoves.RunSwing(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(AxeRubyRaider), "BigSwingMove")]
internal static class AxeRubyRaiderBigSwingDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(AxeRubyRaider __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = RubyRaidersDanmakuMoves.RunBigSwing(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(AssassinRubyRaider), "KillshotMove")]
internal static class AssassinRubyRaiderKillshotDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(AssassinRubyRaider __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = RubyRaidersDanmakuMoves.RunKillshot(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(AssassinRubyRaider), "GenerateMoveStateMachine")]
internal static class AssassinRubyRaiderIntentPatch
{
    private static readonly MethodInfo SetIntentsMethod =
        typeof(MoveState).GetProperty(nameof(MoveState.Intents))?.GetSetMethod(nonPublic: true)
        ?? throw new InvalidOperationException("MoveState.Intents setter is missing.");

    [HarmonyPostfix]
    private static void Postfix(ref MonsterMoveStateMachine __result)
    {
        if (__result.States.TryGetValue("KILLSHOT_MOVE", out var state) && state is MoveState move)
        {
            SetIntentsMethod.Invoke(
                move,
                [new AbstractIntent[] { new SingleAttackIntent(RubyRaidersDanmakuMoves.GetKillshotDamage()) }]);
        }
    }
}

[HarmonyPatch(typeof(BruteRubyRaider), "BeatMove")]
internal static class BruteRubyRaiderBeatDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(BruteRubyRaider __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = RubyRaidersDanmakuMoves.RunBeat(__instance, targets);
        return false;
    }
}

/// <summary>怒吼不进弹场。原版力量结算完后，同场劫掠者的下一轮弹幕升一档。</summary>
[HarmonyPatch(typeof(BruteRubyRaider), "RoarMove")]
internal static class BruteRubyRaiderRoarStrengthenPatch
{
    [HarmonyPostfix]
    private static void Postfix(BruteRubyRaider __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return;

        var original = __result;
        __result = IncrementAfterRoarAsync(original);
    }

    private static async Task IncrementAfterRoarAsync(Task original)
    {
        await original;
        DanmakuStrengthenCounter.Increment();
    }
}

[HarmonyPatch(typeof(CrossbowRubyRaider), "ReloadMove")]
internal static class CrossbowRubyRaiderReloadDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(CrossbowRubyRaider __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = RubyRaidersDanmakuMoves.RunReload(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(CrossbowRubyRaider), "FireMove")]
internal static class CrossbowRubyRaiderFireDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(CrossbowRubyRaider __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = RubyRaidersDanmakuMoves.RunFire(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(TrackerRubyRaider), "TrackMove")]
internal static class TrackerRubyRaiderTrackDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(TrackerRubyRaider __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = RubyRaidersDanmakuMoves.RunTrack(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(TrackerRubyRaider), "HoundsMove")]
internal static class TrackerRubyRaiderHoundsDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(TrackerRubyRaider __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = RubyRaidersDanmakuMoves.RunHounds(__instance, targets);
        return false;
    }
}
