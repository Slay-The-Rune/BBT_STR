using System.Collections.Generic;
using System.Threading.Tasks;
using BBT_STR.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Cards.Danmaku;

/// <summary>物品消耗 32% TP，恢复生命并结束回合。</summary>
public sealed class ActItemCard : DanmakuActTpCostCardBase
{
    protected override float TpCostPercent => 32f;

    protected override IEnumerable<DynamicVar> CanonicalVars => [new HealVar(14m)];

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        [.. base.CanonicalKeywords, CardKeyword.Exhaust];

    public override string PortraitPath => PlaceholderPortraitPath;

    protected override void OnUpgrade() => DynamicVars.Heal.UpgradeValueBy(3m);

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(Owner);

        SpendTpCost();
        await CreatureCmd.Heal(Owner.Creature, DynamicVars.Heal.BaseValue);
        PlayerCmd.EndTurn(Owner, canBackOut: false);
    }
}
