using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Act4;

[RegisterPower]
public sealed class TwistedPlaguePower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override PowerAssetProfile AssetProfile => new(
        IconPath: "res://images/atlases/power_atlas.sprites/illusion_power.tres",
        BigIconPath: "res://images/powers/illusion_power.png");
}

[RegisterPower]
public sealed class ArchitectInvinciblePower : ModPowerTemplate
{
    private int _lost;
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public override int DisplayAmount => Math.Max(0, Amount - _lost);
    public override PowerAssetProfile AssetProfile => new(
        IconPath: "res://images/atlases/power_atlas.sprites/hardened_shell_power.tres",
        BigIconPath: "res://images/powers/hardened_shell_power.png");

    public override Task AfterDamageReceived(PlayerChoiceContext choiceContext, Creature target,
        DamageResult result, ValueProp props, Creature? dealer, CardModel? cardSource)
    {
        if (target == Owner && result.UnblockedDamage > 0)
        {
            _lost += result.UnblockedDamage;
            InvokeDisplayAmountChanged();
        }
        return Task.CompletedTask;
    }

    public override Task BeforeSideTurnStart(PlayerChoiceContext choiceContext, CombatSide side,
        IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (side == CombatSide.Player && _lost != 0)
        {
            _lost = 0;
            InvokeDisplayAmountChanged();
        }
        return Task.CompletedTask;
    }
}

// The virtual HP loss hooks have incompatible signatures in v0.114 and v0.115.
// Both versions expose this final value for actual damage and previews.
[HarmonyPatch(typeof(Hook), nameof(Hook.ModifyHpLost))]
internal static class ArchitectHpLossPatch
{
    private static void Postfix(Creature target, HpLossHookPhase phases, ref decimal __result)
    {
        if (target?.Monster is not PlagueArchitect boss || (phases & HpLossHookPhase.AfterOsty) == 0)
            return;

        if (boss.IsSealed)
            __result = 0;
        else if (target.GetPower<ArchitectInvinciblePower>() is { } cap)
            __result = Math.Min(__result, cap.DisplayAmount);
    }
}
