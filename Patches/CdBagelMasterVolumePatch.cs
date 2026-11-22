using BBT_STR.Relics;
using HarmonyLib;
using MegaCrit.Sts2.Core.Saves;

namespace BBT_STR.Patches;

/// <summary>全局音量一变，就让 CD百吉饼图标上的数字按新音量重算。</summary>
[HarmonyPatch(typeof(SettingsSave), nameof(SettingsSave.VolumeMaster), MethodType.Setter)]
internal static class CdBagelMasterVolumePatch
{
    private static void Postfix() => CdBagel.NotifyLocalVolumeChanged();
}
