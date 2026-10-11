using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Afflictions;
using MegaCrit.Sts2.Core.Models.Powers;

namespace BBT_STR.Combat;

/// <summary>
/// 缠身的第二效果：打出攻击牌时，按能量费用扣 TP。缠结本身的 +1 费不计入。
/// 打击 1 费扣 8% TP；X 费扣 (8×X)% TP。
/// </summary>
internal static class EntangledTpCost
{
    internal const float PercentPerEnergy = 8f;

    internal static bool HasEnoughTp(CardModel card)
    {
        if (!Applies(card))
            return true;

        var energy = PreviewEnergyUnits(card);
        if (energy <= 0)
            return true;

        return DanmakuTpCardSupport.HasEnoughTp(energy * PercentPerEnergy, card.Owner);
    }

    internal static void TrySpend(CardModel card)
    {
        if (!Applies(card))
            return;

        var energy = SpentEnergyUnits(card);
        if (energy <= 0)
            return;

        DanmakuTpCardSupport.SpendTpPercent(energy * PercentPerEnergy, card.Owner);
    }

    private static bool Applies(CardModel card) =>
        card.Affliction is Entangled
        && card.Type == CardType.Attack
        && DanmakuTpCardSupport.IsTpBarActive;

    /// <summary>打出前：X 费按当前能量预估。</summary>
    private static int PreviewEnergyUnits(CardModel card)
    {
        if (card.EnergyCost.CostsX)
            return Math.Max(0, card.Owner?.PlayerCombatState?.Energy ?? 0);

        return PrintedEnergyUnits(card);
    }

    /// <summary>能量已经扣过：X 用实际打出的 X。</summary>
    private static int SpentEnergyUnits(CardModel card)
    {
        if (card.EnergyCost.CostsX)
            return Math.Max(0, card.ResolveEnergyXValue());

        return PrintedEnergyUnits(card);
    }

    private static int PrintedEnergyUnits(CardModel card)
    {
        var cost = card.EnergyCost.GetWithModifiers(CostModifiers.All);
        if (card.Owner?.Creature.GetPower<TangledPower>() is { } tangled)
            cost = Math.Max(0, cost - (int)tangled.Amount);

        return Math.Max(0, cost);
    }
}
