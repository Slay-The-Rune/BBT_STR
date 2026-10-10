using System.Collections.Generic;
using System.Threading.Tasks;
using BBT_STR.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models.CardPools;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Cards.Danmaku;

/// <summary>[钃勮兘] / Accumulate Energy 鈥?ACT 琛嶇敓锛?6% TP锛岃幏寰?1 鑳介噺锛岃繑鍥炴墜鐗屻€?/summary>
[RegisterCard(typeof(TokenCardPool))]
public sealed class ActAccumulateEnergyCard : DanmakuActTpCostCardBase
{
    protected override float TpCostPercent => 16f;

    protected override IEnumerable<DynamicVar> CanonicalVars => [new EnergyVar(1)];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips => [EnergyHoverTip];

    public override CardAssetProfile AssetProfile => new(
        PortraitPath: "res://BBT_STR/images/cards/HarmonicResonanceCard.png");

    protected override void OnUpgrade() => DynamicVars.Energy.UpgradeValueBy(1m);

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(Owner);

        SpendTpCost();
        await PlayerCmd.GainEnergy(DynamicVars.Energy.IntValue, Owner);
    }
}
