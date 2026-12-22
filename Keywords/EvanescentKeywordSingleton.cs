using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Keywords;

/// <summary>缥缈关键词：回合末（清空手牌前）将非消耗堆中的缥缈牌消耗。</summary>
public sealed class EvanescentKeywordSingleton : RunModel
{
    public override Task BeforeFlush(PlayerChoiceContext choiceContext, Player player) =>
        EvanescentKeywordLogic.ExhaustPlayerEvanescentCards(choiceContext, player);
}
