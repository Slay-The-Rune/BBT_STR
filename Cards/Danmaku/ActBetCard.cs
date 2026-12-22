using System.Collections.Generic;
using System.Threading.Tasks;
using BBT_STR.Combat;
using BBT_STR.Powers;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Cards.Danmaku;

/// <summary>下注消耗 24% TP，提升擦弹收益。无伤时在下回合返还消耗。</summary>
public sealed class ActBetCard : DanmakuActTpCostCardBase
{
    protected override float TpCostPercent => 24f;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        [.. base.CanonicalKeywords, CardKeyword.Exhaust];

    public override string PortraitPath => PlaceholderPortraitPath;

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(Owner);

        SpendTpCost();
        await PowerCmd.Apply<BetPower>(choiceContext, Owner.Creature, 1m, Owner.Creature, cardPlay.Card);
    }
}
