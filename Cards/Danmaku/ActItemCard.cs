using System.Collections.Generic;
using System.Threading.Tasks;
using BBT_STR.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models.CardPools;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Cards.Danmaku;

/// <summary>[鐗╁搧] / ITEM 鈥?ACT 琛嶇敓锛?2% TP锛屽洖澶?14 鐢熷懡锛岀粨鏉熷洖鍚堬紝娑堣€椼€?/summary>
[RegisterCard(typeof(TokenCardPool))]
public sealed class ActItemCard : DanmakuActTpCostCardBase
{
    protected override float TpCostPercent => 32f;

    protected override IEnumerable<DynamicVar> CanonicalVars => [new HealVar(14m)];

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        [.. base.CanonicalKeywords, CardKeyword.Exhaust];

    public override CardAssetProfile AssetProfile => new(PortraitPath: PlaceholderPortraitPath);

    protected override void OnUpgrade() => DynamicVars.Heal.UpgradeValueBy(3m);

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(Owner);

        SpendTpCost();
        await CreatureCmd.Heal(Owner.Creature, DynamicVars.Heal.BaseValue);
        PlayerCmd.EndTurn(Owner, canBackOut: false);
    }
}
