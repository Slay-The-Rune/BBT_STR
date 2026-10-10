using BBT_STR.Combat;
using BBT_STR.Events;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Audio;

namespace BBT_STR.Patches;

[HarmonyPatch(typeof(NAudioManager), nameof(NAudioManager.SetBgmVol))]
internal static class DanmakuMusicBgmVolumeSyncPatch
{
    [HarmonyPostfix]
    private static void Postfix()
    {
        DanmakuCombatMusic.OnBgmVolumeChanged();
        MossEggTreeMusic.OnBgmVolumeChanged();
    }
}

[HarmonyPatch(typeof(NAudioManager), nameof(NAudioManager.SetMasterVol))]
internal static class DanmakuMusicMasterVolumeSyncPatch
{
    [HarmonyPostfix]
    private static void Postfix()
    {
        DanmakuCombatMusic.OnMasterVolumeChanged();
        MossEggTreeMusic.OnMasterVolumeChanged();
    }
}
