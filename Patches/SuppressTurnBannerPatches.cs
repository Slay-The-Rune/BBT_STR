using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace BBT_STR.Patches;

/// <summary>禁用原版屏幕中央「玩家回合 / 敌人回合」标语。</summary>
[HarmonyPatch(typeof(NPlayerTurnBanner), nameof(NPlayerTurnBanner.Create))]
internal static class SuppressPlayerTurnBannerPatch
{
    private static bool Prefix(ref NPlayerTurnBanner? __result)
    {
        __result = null;
        return false;
    }
}

/// <summary>禁用原版屏幕中央「敌人回合」标语。</summary>
[HarmonyPatch(typeof(NEnemyTurnBanner), nameof(NEnemyTurnBanner.Create))]
internal static class SuppressEnemyTurnBannerPatch
{
    private static bool Prefix(ref NEnemyTurnBanner? __result)
    {
        __result = null;
        return false;
    }
}
