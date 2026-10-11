using System.Reflection;
using System.Threading.Tasks;
using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;

namespace BBT_STR.Patches;

/// <summary>缠身打出攻击牌时额外扣 TP。能量结算完成后再扣，X 费用实际打出的 X。</summary>
[HarmonyPatch(typeof(CardModel), nameof(CardModel.SpendResources))]
internal static class EntangledTpCostPatch
{
    [HarmonyPostfix]
    private static void Postfix(CardModel __instance, ref Task<(int, int)> __result)
    {
        var card = __instance;
        var inner = __result;
        __result = SpendThenChargeAsync(inner, card);
    }

    private static async Task<(int, int)> SpendThenChargeAsync(Task<(int, int)> inner, CardModel card)
    {
        var result = await inner;
        EntangledTpCost.TrySpend(card);
        return result;
    }
}

/// <summary>缠身的攻击牌，TP 不够则不能打出。</summary>
[HarmonyPatch]
internal static class EntangledTpPlayabilityPatch
{
    private static MethodBase TargetMethod() =>
        AccessTools.Method(
            typeof(CardModel),
            nameof(CardModel.CanPlay),
            [typeof(UnplayableReason).MakeByRefType(), typeof(AbstractModel).MakeByRefType()])!;

    [HarmonyPostfix]
    private static void Postfix(CardModel __instance, ref UnplayableReason reason, ref bool __result)
    {
        if (!__result)
            return;

        if (EntangledTpCost.HasEnoughTp(__instance))
            return;

        reason |= UnplayableReason.BlockedByCardLogic;
        __result = false;
    }
}

/// <summary>缠结挂上时把藤蔓盖到 TP 条上，效果结束时拿掉。</summary>
[HarmonyPatch(typeof(TangledPower), nameof(TangledPower.AfterApplied))]
internal static class TangledPowerBindTpBarPatch
{
    [HarmonyPrefix]
    private static void Prefix(TangledPower __instance)
    {
        if (__instance.Owner?.Player is Player player && LocalContext.IsMe(player))
        {
            DanmakuTpBarHost.SetEntangled(true);
            EntangledTpCardBadge.Refresh(player);
        }
    }
}

[HarmonyPatch(typeof(TangledPower), nameof(TangledPower.AfterRemoved))]
internal static class TangledPowerUnbindTpBarPatch
{
    [HarmonyPostfix]
    private static void Postfix(Creature oldOwner)
    {
        if (oldOwner.Player is Player player && LocalContext.IsMe(player))
        {
            DanmakuTpBarHost.SetEntangled(false);
            EntangledTpCardBadge.Refresh(player);
        }
    }
}
