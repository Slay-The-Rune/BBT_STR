using System.Collections.Generic;
using System.Threading.Tasks;
using BBT_STR.Cards.Danmaku;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Powers;

/// <summary>每个玩家回合抽牌前将一张「行动」加入持有者的手牌。</summary>
public sealed class ActPower : PowerModel, IStrPowerArt
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    string IStrPowerArt.Art => "res://BBT_STR/images/powers/ACTPower.png";

    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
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
