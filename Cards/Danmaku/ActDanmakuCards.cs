using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Cards.Danmaku;

/// <summary>ACT 鐗屼笌琛嶇敓閫夐」鐢熸垚銆?/summary>
public static class ActDanmakuCards
{
    public static async Task AddActCardToPlayer(Player player, ICombatState combatState)
    {
        if (CombatManager.Instance.IsOverOrEnding || !player.Creature.IsAlive)
            return;

        var actCard = combatState.CreateCard<ActCard>(player);
        await CardPileCmd.AddGeneratedCardToCombat(actCard, PileType.Hand, player);
    }

    public static List<CardModel> CreateActChoiceOptions(ICombatState combatState, Player player) =>
    [
        combatState.CreateCard<ActDefendCard>(player),
        combatState.CreateCard<ActItemCard>(player),
        combatState.CreateCard<ActAccumulateEnergyCard>(player),
        combatState.CreateCard<ActBetCard>(player),
    ];
}
