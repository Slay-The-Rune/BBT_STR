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
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Powers;

/// <summary>
/// [鍘嬭揩] 鈥?鎸傚湪鐜╁韬笂鐨勫彲鍫嗗彔 debuff锛氭墦鍑烘妧鑳界墝娑堣€楃瓑鍚屼簬灞傛暟鐧惧垎姣旂殑 TP锛? 灞?= 4% TP锛夛紝灞傛暟涓嶄細鍦ㄥ洖鍚堢粨鏉熸椂娓呴櫎銆?
/// </summary>
[RegisterPower]
public sealed class TPSuppressPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Debuff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        IconPath: "res://BBT_STR/images/powers/TPSuppressPower.png",
        BigIconPath: "res://BBT_STR/images/powers/TPSuppressPower.png");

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
