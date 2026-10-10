using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Keywords;

internal static class EvanescentKeywordLogic
{
    private static readonly PileType[] EvanescentPileTypes =
    [
        PileType.Hand,
        PileType.Discard,
        PileType.Draw,
    ];

    internal static bool HasEvanescent(CardModel card) =>
        card.Keywords.Contains(EvanescentKeyword.Evanescent);

    internal static async Task ExhaustPlayerEvanescentCards(PlayerChoiceContext choiceContext, Player player)
    {
        var toExhaust = new List<CardModel>();
        foreach (var pileType in EvanescentPileTypes)
        {
            foreach (var card in pileType.GetPile(player).Cards)
            {
                if (card.Pile?.Type == PileType.Exhaust || !HasEvanescent(card))
                    continue;

                toExhaust.Add(card);
            }
        }

        if (toExhaust.Count == 0)
            return;

        foreach (var card in toExhaust)
        {
            if (card.Pile?.Type == PileType.Exhaust)
                continue;

            await CardCmd.Exhaust(choiceContext, card, causedByEthereal: false);
        }
    }
}
