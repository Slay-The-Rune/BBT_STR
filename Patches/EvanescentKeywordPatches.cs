using System.Reflection;
using BBT_STR.Cards.Danmaku;
using BBT_STR.Keywords;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Patches;

[HarmonyPatch(typeof(HoverTipFactory), nameof(HoverTipFactory.FromKeyword), typeof(CardKeyword))]
internal static class EvanescentHintPatch
{
    private static bool Prefix(CardKeyword __0, ref IHoverTip __result)
    {
        if (__0 != EvanescentKeyword.Evanescent)
            return true;
        __result = new HoverTip(new LocString("card_keywords", EvanescentKeyword.Entry + ".title"),
            new LocString("card_keywords", EvanescentKeyword.Entry + ".description"));
        return false;
    }
}

[HarmonyPatch]
internal static class EvanescentTextPatch
{
    private static IEnumerable<MethodBase> TargetMethods() =>
        typeof(CardModel).GetMethods(BindingFlags.Public | BindingFlags.Instance).Where(m =>
            m.ReturnType == typeof(string) &&
            m.Name is nameof(CardModel.GetDescriptionForPile) or nameof(CardModel.GetDescriptionForUpgradePreview));

    private static void Postfix(CardModel __instance, ref string __result)
    {
        if (__instance is not DanmakuActCardBase || !EvanescentKeywordLogic.HasEvanescent(__instance))
            return;
        var label = new LocString("card_keywords", EvanescentKeyword.Entry + ".title").GetFormattedText();
        var period = new LocString("card_keywords", "PERIOD").GetRawText();
        var prefix = $"[gold]{label}[/gold]{period}";
        __result = string.IsNullOrEmpty(__result) ? prefix : prefix + "\n" + __result;
    }
}
