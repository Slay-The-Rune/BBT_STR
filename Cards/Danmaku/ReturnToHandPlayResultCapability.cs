using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Models.Capabilities;

namespace BBT_STR.Cards.Danmaku;

[RegisterModelCapability]
[RegisterDefaultModelCapability(typeof(ActAccumulateEnergyCard))]
internal sealed class ReturnToHandPlayResultCapability : CardCapability, ICardPlayResultContributor
{
    public PileType? GetResultPileTypeForCardPlay(CardModel owner) => PileType.Hand;
}
