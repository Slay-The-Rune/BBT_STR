using System.Collections.Generic;
using System.Threading.Tasks;
using BBT_STR.Combat;
using HarmonyLib;
using BBT_STR.Combat.Patterns;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Patches;

/// <summary>原版 <see cref="SnappingJaxfruit"/> 弹幕化：能量球 <c>id=47</c>；结算后全局 <c>d+1</c>。</summary>
internal static class SnappingJaxfruitDanmakuMoves
{
    internal const int EnergyOrbDanmakuPatternId = 47;

    internal static int GetEnergyDamage() =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 4, 3);

    internal static Task RunEnergyOrb(SnappingJaxfruit jaxfruit, IReadOnlyList<Creature> targets)
    {
        _ = targets;

        // 这一轮要被扼杀者吊起来：光球改由尾钩上零散射出，这一招整段不放，也不加力量。
        if (Hanging(jaxfruit) || DanmakuSlitheringStrangler.WillHangThisTurn(jaxfruit.Creature))
            return Task.CompletedTask;

        var finished = false;
        return DanmakuPhase.RunThenSettleAsync(
            async () => finished = await EnergyOrbAsync(jaxfruit),
            async () =>
            {
                if (finished && !jaxfruit.Creature.IsDead)
                    await GainStrengthAsync(jaxfruit);
            });
    }

    private static bool Hanging(SnappingJaxfruit jaxfruit)
    {
        var visuals = NCombatRoom.Instance?.GetCreatureNode(jaxfruit.Creature)?.Visuals;
        return DanmakuSlitheringStranglerLashPattern.DanmakuPartnerVisuals.IsRidden(visuals);
    }

    /// <returns>能量球完整放完。中途被吊起来就算没放。</returns>
    private static async Task<bool> EnergyOrbAsync(SnappingJaxfruit jaxfruit)
    {
        if (Hanging(jaxfruit))
            return false;

        if (!jaxfruit.Creature.IsDead)
            _ = CreatureCmd.TriggerAnim(jaxfruit.Creature, "Cast", 0.25f);

        await DanmakuPatternResolver.RunForMoveAsync(jaxfruit, EnergyOrbDanmakuPatternId, GetEnergyDamage());
        return !jaxfruit.Creature.IsDead && !Hanging(jaxfruit);
    }

    private static async Task GainStrengthAsync(SnappingJaxfruit jaxfruit)
    {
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
