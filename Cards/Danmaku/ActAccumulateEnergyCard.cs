using System.Collections.Generic;
using System.Threading.Tasks;
using BBT_STR.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Cards.Danmaku;

/// <summary>蓄能消耗 16% TP，获得能量并返回手牌。</summary>
public sealed class ActAccumulateEnergyCard : DanmakuActTpCostCardBase
{
    protected override float TpCostPercent => 16f;

    protected override IEnumerable<DynamicVar> CanonicalVars => [new EnergyVar(1)];

    protected override IEnumerable<IHoverTip> ExtraHoverTips => [EnergyHoverTip];

    public override string PortraitPath => "res://BBT_STR/images/cards/HarmonicResonanceCard.png";

    protected override CardLocation GetResultLocationForCardPlay()
    {
        var result = base.GetResultLocationForCardPlay();
        // Preserve the previous unconditional return, including temporary exhaust.
        // The base call still consumes one-shot flags before other models see the result.
        result.pileType = PileType.Hand;
        return result;
    }

    protected override void OnUpgrade() => DynamicVars.Energy.UpgradeValueBy(1m);

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(Owner);

        SpendTpCost();
        await PlayerCmd.GainEnergy(DynamicVars.Energy.IntValue, Owner);
    }
}
