using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models.CardPools;
using STS2RitsuLib.Cards.DynamicVars;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Cards.Danmaku;

/// <summary>[行动] / ACT — 从物品、蓄能、下注中选择加入手牌。纠缠，消耗。</summary>
[RegisterCard(typeof(TokenCardPool))]
public sealed class ActCard : DanmakuActCardBase
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new CardsVar(1)];

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        [.. base.CanonicalKeywords, CardKeyword.Exhaust];

    private const string ActPortraitPath = "res://BBT_STR/images/cards/ActCard.png";

    public override CardAssetProfile AssetProfile => new(PortraitPath: ActPortraitPath);

    protected override void OnUpgrade() => DynamicVars.Cards.UpgradeValueBy(1m);

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(Owner);

        if (CombatManager.Instance.IsOverOrEnding || !Owner.Creature.IsAlive)
            return;

        var combatState = Owner.Creature.CombatState;
        if (combatState == null)
            return;

        var options = ActDanmakuCards.CreateActChoiceOptions(combatState, Owner);
        if (options.Count == 0)
            return;

        var pickCount = DynamicVars.Cards.IntValue;
        for (var i = 0; i < pickCount; i++)
        {
            var canSkip = i > 0;
            var selected = await ActDanmakuCardSelect.ChooseOneAsync(choiceContext, options, Owner, canSkip);
            if (selected == null)
                break;

            var handCard = combatState.CreateCard(selected.CanonicalInstance, Owner);
            await CardPileCmd.AddGeneratedCardToCombat(handCard, PileType.Hand, Owner);
        }
    }
}
