using MegaCrit.Sts2.Core.Entities.Cards;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Afflictions;

/// <summary>
/// [鍘嬭揩] 鍗＄墝渚佃殌 鈥?瑙嗚鏍囪锛堝€熺敤 tainted 璐村浘锛夛紱瀹為檯 TP 娑堣€椾笌鍙墦鍑哄垽瀹氱敱鐜╁韬笂鐨?<see cref="TPSuppressPower"/> 椹卞姩銆?
/// </summary>
[RegisterAffliction]
public sealed class OppressionAffliction : ModAfflictionTemplate
{
    private const string TaintedOverlayScenePath = "res://scenes/cards/overlays/afflictions/tainted.tscn";

    public override bool IsStackable => true;

    public override bool HasExtraCardText => true;

    public override string? CustomOverlayScenePath => TaintedOverlayScenePath;

    public override bool CanAfflictCardType(CardType cardType) => cardType == CardType.Skill;
}
