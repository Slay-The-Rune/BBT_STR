using MegaCrit.Sts2.Core.Entities.Cards;
using STS2RitsuLib.Content;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Keywords;

namespace BBT_STR.Keywords;

[RegisterOwnedCardKeyword(nameof(Evanescent), CardDescriptionPlacement = ModKeywordCardDescriptionPlacement.BeforeCardDescription)]
public sealed class EvanescentKeyword
{
    public static readonly CardKeyword Evanescent = ModContentRegistry
        .GetQualifiedKeywordId(nameof(BBT_STR), nameof(Evanescent))
        .GetModCardKeyword();
}
