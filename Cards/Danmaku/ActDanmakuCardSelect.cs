using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Debug;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Exceptions;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Screens.CardSelection;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.TestSupport;

namespace BBT_STR.Cards.Danmaku;

/// <summary>ACT 閫夌墝锛氫笌椋炴簠 / 鎶€鑳借嵂姘寸浉鍚岀殑銆岄€夋嫨涓€寮犵墝銆嶇晫闈紙鏀寔 4 寮犻€夐」锛夈€?/summary>
internal static class ActDanmakuCardSelect
{
    private static readonly PropertyInfo? RunSelectors = typeof(RunManager).GetProperty("CardSelectorStack");
    private static readonly MethodInfo? PlayerSelector = RunSelectors?.PropertyType.GetMethod("GetSelector", [typeof(Player)]);
    private static readonly PropertyInfo? LocalSelector = RunSelectors?.PropertyType.GetProperty("LocalSelector");
    private static readonly PropertyInfo? LegacySelector = typeof(CardSelectCmd).GetProperty("Selector");

    internal static async Task<CardModel?> ChooseOneAsync(
        PlayerChoiceContext context,
        IReadOnlyList<CardModel> cards,
        Player player,
        bool canSkip = false)
    {
        if (cards.Count == 0)
        {
            ReportSoftlock();
            return null;
        }

        uint choiceId = RunManager.Instance.PlayerChoiceSynchronizer.ReserveChoiceId(player);
        await context.SignalPlayerChoiceBegun(player, PlayerChoiceOptions.None);

        CardModel? result;
        if (ShouldSelectLocalCard(player))
        {
            NPlayerHand.Instance?.CancelAllCardPlay();
            if (GetSelector(player) is { } selector)
            {
                result = (await selector.GetSelectedCards(cards, canSkip ? 0 : 1, 1)).FirstOrDefault();
            }
            else
            {
                NChooseACardSelectionScreen? screen = NChooseACardSelectionScreen.ShowScreen(cards, canSkip);
                if (screen == null)
                    result = cards[0];
                else
                {
                    foreach (CardModel card in cards)
                        SaveManager.Instance.MarkCardAsSeen(card);
                    result = (await screen.CardsSelected()).FirstOrDefault();
                }
            }

            int index = result == null ? -1 : cards.ToList().IndexOf(result);
            RunManager.Instance.PlayerChoiceSynchronizer.SyncLocalChoice(
                player,
                choiceId,
                PlayerChoiceResult.FromIndex(index));
        }
        else
        {
            int index = (await RunManager.Instance.PlayerChoiceSynchronizer.WaitForRemoteChoice(player, choiceId))
                .AsIndex();
            result = index < 0 ? null : cards[index];
        }

        await context.SignalPlayerChoiceEnded();
        return result;
    }

    private static bool ShouldSelectLocalCard(Player player) =>
        LocalContext.IsMe(player) && RunManager.Instance.NetService.Type != NetGameType.Replay;

    private static ICardSelector? GetSelector(Player player)
    {
        if (RunSelectors?.GetValue(RunManager.Instance) is { } stack)
            return (PlayerSelector?.Invoke(stack, [player]) ?? LocalSelector?.GetValue(stack)) as ICardSelector;

        return LegacySelector?.GetValue(null) as ICardSelector;
    }

    private static void ReportSoftlock()
    {
        const string message =
            "ACT card selection was about to be shown with 0 options. Returning empty to prevent softlock.";
        Log.Error(message);
        SentryService.CaptureException(new SoftlockException(message));
    }
}
