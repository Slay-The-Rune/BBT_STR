using HarmonyLib;
using MegaCrit.Sts2.Core.Localization;

namespace BBT_STR.Patches;

[HarmonyPatch(typeof(LocManager), nameof(LocManager.Initialize))]
internal static class ModLocalizationReadyPatch
{
    private static void Postfix() => StrLocalization.Register();
}
