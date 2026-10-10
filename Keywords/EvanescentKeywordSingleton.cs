using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Models;

namespace BBT_STR.Keywords;

/// <summary>缥缈关键词：回合末（清空手牌前）将非消耗堆中的缥缈牌消耗。</summary>
[RegisterSingleton]
public sealed class EvanescentKeywordSingleton : HookedSingletonModel
{
    public EvanescentKeywordSingleton()
        : base(HookType.Combat)
    {
    }

    public override Task BeforeFlush(PlayerChoiceContext choiceContext, Player player) =>
        EvanescentKeywordLogic.ExhaustPlayerEvanescentCards(choiceContext, player);
}
