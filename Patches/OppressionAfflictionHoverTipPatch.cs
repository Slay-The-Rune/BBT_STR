using System.Collections.Generic;
using BBT_STR.Afflictions;
using BBT_STR.Powers;
using HarmonyLib;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Patches;

/// <summary>
/// [压迫] 侵蚀悬停提示：仅显示带图标的 Power 提示（层数取自侵蚀 Amount），避免与无图标侵蚀提示重复。
/// </summary>
[HarmonyPatch(typeof(AfflictionModel), nameof(AfflictionModel.HoverTips), MethodType.Getter)]
internal static class OppressionAfflictionHoverTipPatch
{
    [HarmonyPostfix]
    private static void Postfix(AfflictionModel __instance, ref IEnumerable<IHoverTip> __result)
    {
        if (__instance is not OppressionAffliction)
            return;

        __result = [HoverTipFactory.FromPower<TPSuppressPower>((int)__instance.Amount)];
    }
}
