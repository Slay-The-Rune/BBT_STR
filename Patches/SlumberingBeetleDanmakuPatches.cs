using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;

namespace BBT_STR.Patches;

[HarmonyPatch]
internal static class SlumberingBeetleDanmakuPatches
{
    private static readonly Func<SlumberingBeetle, int> RolloutDamage = AccessTools.MethodDelegate<Func<SlumberingBeetle, int>>(
        AccessTools.PropertyGetter(typeof(SlumberingBeetle), "RolloutDamage"));

    [HarmonyPrefix]
    [HarmonyPatch(typeof(SlumberingBeetle), "SnoreMove")]
    private static bool Snore(SlumberingBeetle __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = RunMoveAsync(__instance, DanmakuSlumberingBeetleSnorePattern.PatternId, 0);
        return false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(SlumberingBeetle), "RolloutMove")]
    private static bool Rollout(SlumberingBeetle __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = RolloutAsync(__instance);
        return false;
    }

    private static async Task RolloutAsync(SlumberingBeetle beetle)
    {
        await RunMoveAsync(beetle, DanmakuSlumberingBeetleRollPattern.PatternId, RolloutDamage(beetle));
        if (!beetle.Creature.IsAlive || beetle.CombatState is not { } combat || !DanmakuPhase.IsCurrentCombat(combat))
            return;

        await PowerCmd.Apply<StrengthPower>(
            new ThrowingPlayerChoiceContext(), beetle.Creature, 2m, beetle.Creature, null);
    }

    private static Task RunMoveAsync(MonsterModel monster, int patternId, int damage)
    {
        var opening = DanmakuDebugOverride.TryPeekPending(out var pending, out _) && pending != patternId
            ? DanmakuArenaOpenConfig.Default
            : DanmakuArenaOpenConfig.Default with { SoulColor = DanmakuSoulColor.Red };
        return DanmakuPhase.RunAsync(
            () => DanmakuPatternResolver.RunForMoveAsync(monster, patternId, damage), opening);
    }
}
