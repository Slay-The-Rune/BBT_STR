using System.IO;
using Godot;
using MegaCrit.Sts2.Core.Saves;
using STS2RitsuLib.Audio;

namespace BBT_STR.Combat;

/// <summary>
/// 弹幕致死决策界面播放 <c>AUDIO_DEFEAT.ogg</c>，替代原版战败 BGM。
/// </summary>
internal static class DanmakuDefeatMusic
{
    private const string TrackFileName = "AUDIO_DEFEAT.ogg";

    private static IAudioHandle? _activeHandle;

    private static string LooseTrackPath =>
        Path.Combine(Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? "", "audios", TrackFileName);

    internal static void Register() => TryPreload();

    private static void TryPreload()
    {
        if (!File.Exists(LooseTrackPath))
        {
            MainFile.Logger.Warn($"DanmakuDefeatMusic: track not found at {LooseTrackPath}");
            return;
        }

        if (!FmodStudioStreamingFiles.TryPreloadAsStreamingMusic(LooseTrackPath))
            MainFile.Logger.Warn($"DanmakuDefeatMusic: failed to preload {LooseTrackPath}");
    }

    internal static void Start()
    {
        Stop();
        DanmakuCombatMusic.StopForDefeatMusic();

        var handle = FmodStudioStreamingFiles.TryCreateStreamingMusicHandle(
            LooseTrackPath,
            new AudioPlaybackOptions
            {
                AutoPlay = false,
                UseVanillaRouting = true,
                Scope = AudioLifecycleScope.Combat,
                AllowFadeOutOnStop = true,
                DebugName = "TestDanmaku/AUDIO_DEFEAT",
            });

        var explicitPlaySucceeded = handle?.TryPlay();
        if (handle is not { IsValid: true } || explicitPlaySucceeded != true)
        {
            MainFile.Logger.Warn($"DanmakuDefeatMusic: failed to start {LooseTrackPath}");
            return;
        }

        _activeHandle = handle;
        ApplyMixerVolume();
    }

    internal static void Stop()
    {
        if (_activeHandle is { IsValid: true })
        {
            _activeHandle.TryStop(allowFadeOut: true);
            _activeHandle.TryRelease();
        }

        _activeHandle = null;
        if (File.Exists(LooseTrackPath))
            FmodStudioStreamingFiles.TryUnloadFile(LooseTrackPath);
    }

    private static void ApplyMixerVolume()
    {
        if (_activeHandle is not { IsValid: true })
            return;

        _activeHandle.TrySetVolume(GetEffectiveMixerVolume());
    }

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
}
