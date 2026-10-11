using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Afflictions;

namespace BBT_STR.Combat;

/// <summary>
/// 缠身的第二效果：打出攻击牌时，按最终能量费用扣 TP。
/// 含缠结自己的 +1，以及预借时间等其它加减费。打击在缠结后是 2 费，扣 6% TP。
/// X 费打出前按当前能量预估，扣费时用实际打出的 X。0 费不扣。
/// </summary>
internal static class EntangledTpCost
{
    internal const float PercentPerEnergy = 3f;

    /// <summary>
    /// 这张牌现在打出会扣多少 TP。不适用时返回 false。
    /// X 费用按当前能量预估，和 <see cref="HasEnoughTp"/> 同一套规则。
    /// </summary>
    internal static bool TryGetSpendPercent(CardModel card, out float percent, out bool affordable)
    {
        percent = 0f;
        affordable = true;
        if (!Applies(card))
            return false;

        percent = PreviewEnergyUnits(card) * PercentPerEnergy;
        affordable = percent <= 0.001f || DanmakuTpCardSupport.HasEnoughTp(percent, card.Owner);
        return true;
    }

    internal static bool HasEnoughTp(CardModel card)
    {
        if (!TryGetSpendPercent(card, out _, out var affordable))
            return true;

        return affordable;
    }

    internal static void TrySpend(CardModel card)
    {
        if (!Applies(card))
            return;

        var energy = SpentEnergyUnits(card);
        if (energy <= 0)
            return;

        DanmakuTpCardSupport.SpendTpPercent(energy * PercentPerEnergy, card.Owner);
        if (card.Owner != null && LocalContext.IsMe(card.Owner))
            DanmakuTpBarHost.PlayEntangleDrain();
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

        return FinalEnergyUnits(card);
    }

    /// <summary>能量已经扣过：X 用实际打出的 X。</summary>
    private static int SpentEnergyUnits(CardModel card)
    {
        if (card.EnergyCost.CostsX)
            return Math.Max(0, card.ResolveEnergyXValue());

        return FinalEnergyUnits(card);
    }

    /// <summary>牌面上的最终能量费用，含缠结 +1 和其它费用修正。</summary>
    private static int FinalEnergyUnits(CardModel card) =>
        Math.Max(0, card.EnergyCost.GetWithModifiers(CostModifiers.All));
}
