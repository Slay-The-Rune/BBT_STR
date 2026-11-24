using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using Godot;

namespace BBT_STR.Combat;

/// <summary>缩小甲虫：弹末线性缩小比例 → <see cref="ShrinkPower"/>（全避则不施加）。</summary>
internal static class DanmakuShrinkPowerScaling
{
    private const float VanillaCreatureScale = 0.5f;
    internal static uint MaxHundredths => QuantizeHundredths(DanmakuSoul.MaxArenaShrinkFraction);

    internal static float TryGetArenaShrinkFraction(Creature target)
    {
        var player = target.Player;
        if (player == null)
            return 0f;

        return DanmakuArenaHost.Arena?.TryGetSoulForPlayer(player)?.ArenaShrinkFraction ?? 0f;
    }

    internal static decimal ComputeDamageDecrease(float shrinkFraction)
    {
        shrinkFraction = Mathf.Clamp(shrinkFraction, 0f, DanmakuSoul.MaxArenaShrinkFraction);
        return (decimal)(shrinkFraction * 100f);
    }

    internal static float ComputeCreatureScale(float shrinkFraction)
    {
        shrinkFraction = Mathf.Clamp(shrinkFraction, 0f, DanmakuSoul.MaxArenaShrinkFraction);
        return Mathf.Lerp(1f, VanillaCreatureScale, shrinkFraction / DanmakuSoul.MaxArenaShrinkFraction);
    }

    internal static async Task ApplyShrinkPowerAsync(
        PlayerChoiceContext choiceContext,
        IReadOnlyList<Creature> targets,
        Creature applier,
        DanmakuShrinkFractionSync.Cast? cast)
    {
        if (DanmakuBulletResolveAction.UsesActionQueue)
        {
            await DanmakuShrinkFractionSync.CollectAndApplyAsync(cast, targets, applier);
            return;
        }

        foreach (var target in targets)
        {
            var shrinkFraction = target.IsDead ? 0f : TryGetArenaShrinkFraction(target);
            if (target.IsDead || shrinkFraction <= 0f)
                continue;

            await ApplyPowerToTargetAsync(choiceContext, target, applier, shrinkFraction);
        }
    }

    internal static async Task ApplyFromNetworkAsync(Player owner, uint shrinkHundredths, Creature? applier = null)
    {
        var fraction = Mathf.Clamp(shrinkHundredths / 100f, 0f, DanmakuSoul.MaxArenaShrinkFraction);
        var target = owner.Creature;
        if (target == null || target.IsDead || fraction <= 0f)
            return;

        await ApplyPowerToTargetAsync(
            new ThrowingPlayerChoiceContext(),
            target,
            applier ?? TryResolveShrinkerApplier(),
            fraction);
    }

    private static async Task ApplyPowerToTargetAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        Creature? applier,
        float shrinkFraction)
    {
        var power = await PowerCmd.Apply<ShrinkPower>(choiceContext, target, -1m, applier, null);
        if (power == null)
            return;

        power.DynamicVars["DamageDecrease"].BaseValue = ComputeDamageDecrease(shrinkFraction);
        ApplyCreatureScale(target, shrinkFraction);
    }

    internal static uint QuantizeHundredths(float fraction)
    {
        var clamped = Mathf.Clamp(fraction, 0f, DanmakuSoul.MaxArenaShrinkFraction);
        return (uint)Mathf.RoundToInt(clamped * 100f);
    }

    private static Creature? TryResolveShrinkerApplier()
    {
        var combatState = CombatManager.Instance?.DebugOnlyGetState();
        if (combatState == null)
            return null;

        foreach (var enemy in combatState.HittableEnemies)
        {
            if (enemy.Monster is ShrinkerBeetle)
                return enemy;
        }

        return null;
    }

    private static void ApplyCreatureScale(Creature target, float shrinkFraction)
    {
        var scale = ComputeCreatureScale(shrinkFraction);
        NCombatRoom.Instance?.GetCreatureNode(target)?.ScaleTo(scale, 0.75f);
    }
}
