using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Animation;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.Vfx;

namespace BBT_STR.Patches;

[HarmonyPatch(typeof(SpinyToad), "ExplosionMove")]
internal static class SpinyToadExplosionMovePatch
{
    private static bool Prefix(SpinyToad __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = RunAsync(__instance);
        return false;
    }

    private static async Task RunAsync(SpinyToad toad)
    {
        var id = DanmakuSpinyToadExplosionPattern.PatternId;
        var damage = AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 25, 23);
        var combat = toad.CombatState;
        var opening = DanmakuDebugOverride.TryPeekPending(out var pending, out _) && pending != id
            ? DanmakuArenaOpenConfig.Default
            : DanmakuArenaOpenConfig.Default with { SoulColor = DanmakuSoulColor.Red };
        try
        {
            await DanmakuPhase.RunAsync(
                () => DanmakuPatternResolver.RunForMoveAsync(toad, id, damage), opening);
        }
        finally
        {
            if (toad.IsSpiny && toad.Creature.IsAlive && DanmakuPhase.IsCurrentCombat(combat))
            {
                toad.IsSpiny = false;
                DanmakuSpinyToadExplosionPattern.RestoreNakedIdle(toad);
                await PowerCmd.Apply<ThornsPower>(
                    new ThrowingPlayerChoiceContext(), toad.Creature, -5m, toad.Creature, null);
            }
        }
    }
}

[HarmonyPatch(typeof(NSpinyToadVfx), "StartExplosion")]
internal static class SpinyToadBurstParticlesPatch
{
    private static bool Prefix(NSpinyToadVfx __instance) =>
        __instance.GetParent() is not Node2D body || !DanmakuSpinyToadExplosionPattern.SuppressBurst(body);
}

[HarmonyPatch(typeof(SpinyToad), nameof(SpinyToad.GenerateAnimator))]
internal static class SpinyToadNakedIdlePatch
{
    private static readonly AccessTools.FieldRef<CreatureAnimator, AnimState> CurrentState =
        AccessTools.FieldRefAccess<CreatureAnimator, AnimState>("_currentState");

    // The initial state is the vanilla naked idle, including its branch back to Spiked.
    private static void Postfix(CreatureAnimator __result) =>
        __result.AddAnyState(DanmakuSpinyToadExplosionPattern.NakedIdleTrigger, CurrentState(__result));
}
