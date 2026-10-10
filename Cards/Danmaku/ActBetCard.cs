using System.Collections.Generic;
using System.Threading.Tasks;
using BBT_STR.Combat;
using BBT_STR.Powers;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models.CardPools;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Cards.Danmaku;

/// <summary>[涓嬫敞] / Bet 鈥?ACT 琛嶇敓锛?4% TP锛屼笅鍥炲悎鎿﹀脊 +15% TP锛涜嫢涓嬪洖鍚堟湭鍙椾激鍒欒繑杩?24% TP銆傜讥缂堬紝娑堣€椼€?/summary>
[RegisterCard(typeof(TokenCardPool))]
public sealed class ActBetCard : DanmakuActTpCostCardBase
{
    protected override float TpCostPercent => 24f;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        [.. base.CanonicalKeywords, CardKeyword.Exhaust];

    public override CardAssetProfile AssetProfile => new(PortraitPath: PlaceholderPortraitPath);

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(Owner);

        SpendTpCost();
        await PowerCmd.Apply<BetPower>(choiceContext, Owner.Creature, 1m, Owner.Creature, cardPlay.Card);
    }
}
