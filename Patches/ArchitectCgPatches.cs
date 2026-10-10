using System.Threading.Tasks;
using BBT_STR.Events;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models.Events;

namespace BBT_STR.Patches;

/// <summary>
/// 首件六魂为黄或紫时，建筑师结尾的剧情杀改走对应演出。开场对白里的攻击不动。
/// </summary>
[HarmonyPatch(typeof(TheArchitect), "WinRun")]
internal static class ArchitectEndingCgPatch
{
    [HarmonyPrefix]
    private static bool Prefix(TheArchitect __instance, ref Task __result)
    {
        if (ArchitectYellowCg.ShouldPlay(__instance))
        {
            __result = ArchitectYellowCg.PlayEndingAsync(__instance);
            return false;
        }

        if (!ArchitectPurpleCg.ShouldPlay(__instance))
            return true;

        __result = ArchitectPurpleCg.PlayEndingAsync(__instance);
        return false;
    }
}
