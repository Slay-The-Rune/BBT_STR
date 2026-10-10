using System.IO;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Saves;
using STS2RitsuLib;
using STS2RitsuLib.Audio;
using STS2RitsuLib.Data;

namespace BBT_STR.Combat;

/// <summary>
/// 曾用 <c>RakuichiBuster.ogg</c> 替换普通弹幕遭遇 BGM。现已停用，走廊曲保持原版。
/// 战败曲仍会经 <see cref="StopForDefeatMusic"/> 清掉残留句柄。
/// </summary>
internal static class DanmakuCombatMusic
{
    internal const string NormalEncounterTrackFileName = "RakuichiBuster.ogg";

    private static IAudioHandle? _activeHandle;

    private static bool _replaceRunMusicForCombat;

    private static string LooseTrackPath =>
        Path.Combine(Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? "", "audios", NormalEncounterTrackFileName);

    internal static void Register()
    {
        CombatManager.Instance!.CombatEnded += OnCombatEnded;
        RitsuLibFramework.SubscribeLifecycle<RunEndedEvent>(_ => StopForRunExit(), replayCurrentState: false);
    }

    internal static void OnBgmVolumeChanged() => ApplyMixerVolumeToActiveHandle();

    internal static void OnMasterVolumeChanged() => ApplyMixerVolumeToActiveHandle();

    /// <summary>
    /// 松散流式 BGM 不经 FMOD bus；将 music + master bus 音量乘积同步到句柄。
    /// </summary>
    private static void ApplyMixerVolumeToActiveHandle()
    {
        if (_activeHandle is not { IsValid: true })
            return;

        _activeHandle.TrySetVolume(GetEffectiveMixerVolume());
    }

    internal static void SetPitch(float pitch)
    {
        if (_activeHandle is { IsValid: true })
            _activeHandle.TrySetPitch(Mathf.Max(0.05f, pitch));
    }

    internal static void RestorePitch() => SetPitch(1f);

    private static float GetEffectiveMixerVolume()
    {
        var settings = SaveManager.Instance.SettingsSave;
        var musicBus = FmodStudioBusAccess.TryGetVolume(FmodStudioRouting.MusicBus);
        var masterBus = FmodStudioBusAccess.TryGetVolume(FmodStudioRouting.MasterBus);
        if (musicBus < 0f)
            musicBus = Mathf.Pow(settings.VolumeBgm, 2f);
        if (masterBus < 0f)
            masterBus = Mathf.Pow(settings.VolumeMaster, 2f);
        return musicBus * masterBus;
    }

    internal static void StopForRunExit()
    {
        _replaceRunMusicForCombat = false;
        StopPlayback();
    }

    private static void OnCombatEnded(CombatRoom room)
    {
        if (!_replaceRunMusicForCombat)
            return;

        _replaceRunMusicForCombat = false;
        StopPlayback();
        RestoreVanillaRunMusic();
    }

    private static void RestoreVanillaRunMusic() =>
        NRunMusicController.Instance?.StopCustomMusic();

    internal static void StopForDefeatMusic() => StopPlayback();

    private static void StopPlayback()
    {
        if (_activeHandle is { IsValid: true })
        {
            _activeHandle.TryStop(allowFadeOut: true);
            _activeHandle.TryRelease();
        }

        _activeHandle = null;
        FmodStudioStreamingFiles.TryUnloadFile(LooseTrackPath);
    }
}
