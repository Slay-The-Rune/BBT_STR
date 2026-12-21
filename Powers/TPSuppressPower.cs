using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BBT_STR.Afflictions;
using BBT_STR.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Powers;

/// <summary>压迫使技能牌额外消耗等同于层数的 TP 百分比。</summary>
public sealed class TPSuppressPower : PowerModel, IStrPowerArt
{
    public override PowerType Type => PowerType.Debuff;

    public override PowerStackType StackType => PowerStackType.Counter;

    string IStrPowerArt.Art => "res://BBT_STR/images/powers/TPSuppressPower.png";

    internal static float GetTpCostPercent(decimal stacks) => (float)stacks;

    internal static bool HasEnoughTpToPlaySkill(Creature owner)
    {
        var power = owner.GetPower<TPSuppressPower>();
        if (power == null || power.Amount <= 0)
            return true;

        if (!DanmakuTpCardSupport.IsTpBarActive)
            return true;

        return DanmakuTpCardSupport.HasEnoughTp(GetTpCostPercent(power.Amount), owner.Player);
    }

    public override Task BeforeCardPlayed(CardPlay cardPlay)
    {
        if (cardPlay.Card.Owner?.Creature != Owner)
            return Task.CompletedTask;

        if (cardPlay.Card.Type != CardType.Skill || Amount <= 0)
            return Task.CompletedTask;

        if (!DanmakuTpCardSupport.IsTpBarActive)
            return Task.CompletedTask;

        DanmakuTpCardSupport.SpendTpPercent(GetTpCostPercent(Amount), Owner.Player);
        return Task.CompletedTask;
    }

    public override async Task AfterCardEnteredCombat(CardModel card)
    {
        if (card.Affliction != null || card.Type != CardType.Skill)
            return;

        if (card.Owner?.Creature != Owner)
            return;

        await CardCmd.Afflict<OppressionAffliction>(card, Amount);
    }

    public override async Task AfterPowerAmountChanged(
        PlayerChoiceContext choiceContext,
        PowerModel power,
        decimal amount,
        Creature? applier,
        CardModel? cardSource)
    {
        if (power != this)
            return;

        await SyncSkillAfflictionsAsync();
    }

    public override Task AfterRemoved(Creature oldOwner)
    {
        if (oldOwner.CombatState == null)
            return Task.CompletedTask;

        var player = oldOwner.Player;
        if (player?.PlayerCombatState == null)
            return Task.CompletedTask;

        foreach (var card in player.PlayerCombatState.AllCards
                     .Where(card => card.Affliction is OppressionAffliction))
            CardCmd.ClearAffliction(card);

        return Task.CompletedTask;
    }

    private async Task SyncSkillAfflictionsAsync()
    {
        var player = Owner.Player;
        if (player?.PlayerCombatState == null)
            return;

        foreach (var card in player.PlayerCombatState.AllCards.Where(card => card.Type == CardType.Skill))
        {
            if (card.Affliction is OppressionAffliction oppression)
                oppression.Amount = Amount;
            else if (Amount > 0)
                await CardCmd.Afflict<OppressionAffliction>(card, Amount);
        }
    }
}
