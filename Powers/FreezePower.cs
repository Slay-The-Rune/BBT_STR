using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Powers;

[RegisterPower]
public sealed class FreezePower : ModPowerTemplate
{
    private const string IconTexture = "res://BBT_STR/images/powers/freezing.png";
    private static readonly ConditionalWeakTable<Creature, Execution> Executions = new();

    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override PowerAssetProfile AssetProfile => new(IconPath: IconTexture, BigIconPath: IconTexture);

    internal static bool CanFreeze(Creature creature) =>
        creature.IsEnemy && creature.IsMonster && creature.IsAlive
        && !creature.HpDisplay.IsInfinite() && creature.CombatState?.IsLiveCombat() == true;

    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? cardSource, CardPlay? cardPlay)
    {
        if (dealer != Owner || Owner.MaxHp <= 0 || !props.IsPoweredAttack())
            return 0;

        // Apply the Strength adjustment once, directly in the native damage and intent calculation.
        return -(Amount * 10L / Owner.MaxHp);
    }

    public override Task AfterPowerAmountChanged(
        PlayerChoiceContext choiceContext, PowerModel power, decimal amount, Creature? applier, CardModel? cardSource) =>
        power == this && amount > 0 ? TryExecute(Owner, cardSource) : Task.CompletedTask;

    public override Task AfterDamageReceivedLate(
        PlayerChoiceContext choiceContext, Creature target, DamageResult result, ValueProp props,
        Creature? dealer, CardModel? cardSource) =>
        target == Owner && result.UnblockedDamage > 0 ? TryExecute(target, cardSource) : Task.CompletedTask;

    private sealed class Execution
    {
        internal Task? Presentation { get; set; }
    }

    internal static async Task TryExecute(Creature creature, CardModel? source = null)
    {
        if (!CanFreeze(creature) || creature.GetPowerAmount<FreezePower>() < creature.CurrentHp)
            return;

        var execution = new Execution();
        if (!Executions.TryAdd(creature, execution))
            return;

        try
        {
            await CreatureCmd.Kill(creature, source);
            // Finish showing the last enemy's ice before the action gives way to victory.
            if (execution.Presentation != null && CombatManager.Instance.IsEnding)
                await execution.Presentation;
        }
        finally
        {
            Executions.Remove(creature);
        }
    }

    internal static void AttachPresentation(Creature creature, Task presentation)
    {
        if (Executions.TryGetValue(creature, out var execution))
            execution.Presentation = presentation;
    }

    internal static bool IsExecuting(Creature creature) => Executions.TryGetValue(creature, out _);
}
