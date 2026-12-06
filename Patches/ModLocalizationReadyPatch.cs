using BBT_STR.Achievements;
using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.Localization;

namespace BBT_STR.Patches;

[HarmonyPatch(typeof(LocManager), nameof(LocManager.Initialize))]
internal static class ModLocalizationReadyPatch
{
    private static void Postfix()
    {
        StrAchievementLoc.EnsureLocaleHooked();
        EntangledTpLoc.Register();
    }
}
