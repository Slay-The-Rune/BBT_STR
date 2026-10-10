using System.Collections.Generic;
using System.Threading.Tasks;
using BBT_STR.Cards.Danmaku;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Powers;

/// <summary>
/// [琛屽姩] / ACT 鈥?姣忓綋浣犵殑鍥炲悎寮€濮嬫椂锛屽皢 1 寮犺鍔ㄥ姞鍏ヤ綘鐨勬墜鐗屻€備笉鍙爢鍙犮€?
/// </summary>
[RegisterPower]
public sealed class ActPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    public override PowerAssetProfile AssetProfile => new(
        IconPath: "res://BBT_STR/images/powers/ACTPower.png",
        BigIconPath: "res://BBT_STR/images/powers/ACTPower.png");

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        [HoverTipFactory.FromCard<ActCard>()];

    public override async Task BeforeHandDraw(
        Player player,
        PlayerChoiceContext choiceContext,
        ICombatState combatState)
    {
        if (player != Owner.Player)
            return;

        Flash();
        await ActDanmakuCards.AddActCardToPlayer(player, combatState);
    }
}
