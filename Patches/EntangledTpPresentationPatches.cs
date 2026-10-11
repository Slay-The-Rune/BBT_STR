using System.Collections.Generic;
using System.Reflection;
using BBT_STR.Combat;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.UI;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Afflictions;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.HoverTips;

namespace BBT_STR.Patches;

/// <summary>缠身说明改成带上「每点能量 8% TP」，卡面数字在刷新时重画。</summary>
[HarmonyPatch(typeof(AfflictionModel), "DynamicDescription", MethodType.Getter)]
internal static class EntangledDynamicDescriptionPatch
{
    [HarmonyPostfix]
    private static void Postfix(AfflictionModel __instance, ref LocString __result)
    {
        if (__instance is not Entangled || !DanmakuTpCardSupport.IsTpBarActive)
            return;

        var vanilla = EntangledTpLoc.SafeFormatted(__result);
        __result = EntangledTpLoc.Description(__instance, vanilla);
    }
}

[HarmonyPatch(typeof(AfflictionModel), "DynamicExtraCardText", MethodType.Getter)]
internal static class EntangledDynamicExtraCardTextPatch
{
    [HarmonyPostfix]
    private static void Postfix(AfflictionModel __instance, ref LocString? __result)
    {
        if (__instance is not Entangled || !DanmakuTpCardSupport.IsTpBarActive)
            return;

        var vanilla = EntangledTpLoc.SafeFormatted(__result);
        var percent = 0;
        if (__instance.Card is { } card && EntangledTpCost.TryGetSpendPercent(card, out var spend, out _))
            percent = Mathf.RoundToInt(spend);

        __result = EntangledTpLoc.ExtraCardText(__instance, vanilla, percent);
    }
}

[HarmonyPatch(typeof(AfflictionModel), "HasExtraCardText", MethodType.Getter)]
internal static class EntangledHasExtraCardTextPatch
{
    [HarmonyPostfix]
    private static void Postfix(AfflictionModel __instance, ref bool __result)
    {
        if (__instance is Entangled && DanmakuTpCardSupport.IsTpBarActive)
            __result = true;
    }
}

[HarmonyPatch(typeof(PowerModel), "Description", MethodType.Getter)]
internal static class TangledPowerDescriptionPatch
{
    [HarmonyPostfix]
    private static void Postfix(PowerModel __instance, ref LocString __result) =>
        AppendTangledTpRule(__instance, ref __result);

    private static void AppendTangledTpRule(PowerModel power, ref LocString result)
    {
        if (power is not TangledPower || !DanmakuTpCardSupport.IsTpBarActive)
            return;

        result = EntangledTpLoc.PowerDescription(power, EntangledTpLoc.SafeFormatted(result));
    }
}

[HarmonyPatch(typeof(PowerModel), "SmartDescription", MethodType.Getter)]
internal static class TangledPowerSmartDescriptionPatch
{
    [HarmonyPostfix]
    private static void Postfix(PowerModel __instance, ref LocString __result)
    {
        if (__instance is not TangledPower || !DanmakuTpCardSupport.IsTpBarActive)
            return;

        __result = EntangledTpLoc.PowerDescription(__instance, EntangledTpLoc.SafeFormatted(__result));
    }
}

[HarmonyPatch(typeof(NCard), nameof(NCard.UpdateVisuals), typeof(PileType), typeof(CardPreviewMode))]
internal static class EntangledTpCardBadgePatch
{
    [HarmonyPostfix]
    private static void Postfix(NCard __instance, PileType pileType) =>
        EntangledTpCardBadge.OnCardVisualsUpdated(__instance, pileType);
}

[HarmonyPatch(typeof(NCard), "OnFreedToPool")]
internal static class EntangledTpCardBadgeFreePatch
{
    [HarmonyPostfix]
    private static void Postfix(NCard __instance) => EntangledTpCardBadge.OnCardFreed(__instance);
}

/// <summary>悬停或选中卡牌时，让 TP 条预览即将被缠身扣掉的一段。</summary>
[HarmonyPatch]
internal static class EntangledTpHoverTipPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (var method in AccessTools.GetDeclaredMethods(typeof(NHoverTipSet)))
        {
            if (method.Name is not (nameof(NHoverTipSet.CreateAndShow) or nameof(NHoverTipSet.Remove)))
                continue;

            var parameters = method.GetParameters();
            if (parameters.Length == 0 || !typeof(Control).IsAssignableFrom(parameters[0].ParameterType))
                continue;

            yield return method;
        }
    }

    [HarmonyPostfix]
    private static void Postfix(MethodBase __originalMethod, [HarmonyArgument(0)] object arg0)
    {
        if (arg0 is not Control owner)
            return;

        if (__originalMethod.Name == nameof(NHoverTipSet.Remove))
        {
            EntangledTpCardBadge.NotifyUnhover(owner);
            return;
        }

        EntangledTpCardBadge.NotifyHover(owner, ResolveCard(owner));
    }

    private static CardModel? ResolveCard(Node owner)
    {
        for (var current = owner; current != null; current = current.GetParent())
        {
            switch (current)
            {
                case NCard card:
                    return card.Model;
                case NCardHolder holder:
                    return holder.CardModel;
            }
        }

        return null;
    }
}
