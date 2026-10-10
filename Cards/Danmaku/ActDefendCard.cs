using System.Collections.Generic;
using System.Threading.Tasks;
using BBT_STR.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Cards.Danmaku;

/// <summary>[闃插尽] / Defend 鈥?ACT 琛嶇敓锛氳幏寰?16% TP 涓?15 鏍兼尅锛岀粨鏉熷洖鍚堬紝娑堣€椼€?/summary>
[RegisterCard(typeof(TokenCardPool))]
public sealed class ActDefendCard : DanmakuActCardBase
{
    private const float TpGainPercent = 16f;

    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(15m, ValueProp.Move)];

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        [.. base.CanonicalKeywords, CardKeyword.Exhaust];

    public override CardAssetProfile AssetProfile => new(
        PortraitPath: "res://BBT_STR/images/cards/PeepCard.png");

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(4m);

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(Owner);

        DanmakuTpCardSupport.GainTpPercent(TpGainPercent, Owner);
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay);
        PlayerCmd.EndTurn(Owner, canBackOut: false);
    }
}
