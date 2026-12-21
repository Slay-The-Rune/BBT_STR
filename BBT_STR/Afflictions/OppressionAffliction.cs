using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Afflictions;

/// <summary>卡牌覆盖图沿用 Tainted，TP 消耗由 TPSuppressPower 结算。</summary>
public sealed class OppressionAffliction : AfflictionModel
{
    internal const string TaintedOverlayScenePath = "res://scenes/cards/overlays/afflictions/tainted.tscn";

    public override bool IsStackable => true;

    public override bool HasExtraCardText => true;

    public override bool CanAfflictCardType(CardType cardType) => cardType == CardType.Skill;
}
