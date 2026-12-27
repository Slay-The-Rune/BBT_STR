using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Audio;

namespace BBT_STR.Patches;

[HarmonyPatch(typeof(NAudioManager), nameof(NAudioManager.SetBgmVol))]
internal static class DanmakuMusicBgmVolumeSyncPatch
{
    private static void Prefix(ref float __0) => DanmakuTimeStopSounds.Mix(ref __0);
    private static void Postfix(float __0) => StrAudio.SetVolumes(music: __0);
}

[HarmonyPatch(typeof(NAudioManager), nameof(NAudioManager.SetMasterVol))]
internal static class DanmakuMusicMasterVolumeSyncPatch
{
    private static void Postfix(float __0) => StrAudio.SetVolumes(master: __0);
}

[HarmonyPatch(typeof(NAudioManager), nameof(NAudioManager.SetSfxVol))]
internal static class DanmakuSfxVolumeSyncPatch
{
    private static void Postfix(float __0) => StrAudio.SetVolumes(sfx: __0);
}
