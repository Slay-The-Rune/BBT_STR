using System.Reflection;
using BBT_STR.Powers;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Patches;

/// <summary>
/// 玩家身上有 [压迫] 时，TP 不足则技能牌不可打出。
/// </summary>
[HarmonyPatch]
internal static class OppressionAfflictionPlayabilityPatch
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

        if (__instance.Type != CardType.Skill)
            return;

        var owner = __instance.Owner?.Creature;
        if (owner == null)
            return;

        if (TPSuppressPower.HasEnoughTpToPlaySkill(owner))
            return;

        reason |= UnplayableReason.BlockedByCardLogic;
        __result = false;
    }
}
