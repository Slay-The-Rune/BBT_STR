using System.Collections.Generic;
using System.Threading.Tasks;
using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;

namespace BBT_STR.Patches;

/// <summary>原版 <see cref="SnappingJaxfruit"/> 弹幕化：能量球 <c>id=47</c>；结算后全局 <c>d+1</c>。</summary>
internal static class SnappingJaxfruitDanmakuMoves
{
    internal const int EnergyOrbDanmakuPatternId = 47;

    internal static int GetEnergyDamage() =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 4, 3);

    internal static Task RunEnergyOrb(SnappingJaxfruit jaxfruit, IReadOnlyList<Creature> targets) =>
        DanmakuPhase.RunAsync(() => EnergyOrbAsync(jaxfruit, targets));

    private static async Task EnergyOrbAsync(SnappingJaxfruit jaxfruit, IReadOnlyList<Creature> targets)
    {
        _ = targets;

        if (!jaxfruit.Creature.IsDead)
            _ = CreatureCmd.TriggerAnim(jaxfruit.Creature, "Cast", 0.25f);

        await DanmakuPatternResolver.RunForMoveAsync(jaxfruit, EnergyOrbDanmakuPatternId, GetEnergyDamage());

        if (jaxfruit.Creature.IsDead)
            return;

        await PowerCmd.Apply<StrengthPower>(
            new ThrowingPlayerChoiceContext(),
            jaxfruit.Creature,
            2m,
            jaxfruit.Creature,
            null);
        DanmakuStrengthenCounter.Increment();
    }
}

[HarmonyPatch(typeof(SnappingJaxfruit), "EnergyOrb")]
internal static class SnappingJaxfruitEnergyOrbDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(SnappingJaxfruit __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = SnappingJaxfruitDanmakuMoves.RunEnergyOrb(__instance, targets);
        return false;
    }
}
