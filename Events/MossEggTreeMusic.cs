using System.IO;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using STS2RitsuLib;
using STS2RitsuLib.Audio;
using STS2RitsuLib.Data;

namespace BBT_STR.Events;

/// <summary>
/// 蛋树事件 BGM：默认 <c>man.ogg</c>；进入时 1/6 概率彩蛋钢琴曲。
/// 用跑局 Seed + roll 代数做确定性抽取，联机各端结果一致；
/// 保存退出再进可重 roll；一旦抽到钢琴曲则本局锁定，后续不再变动。
/// </summary>
internal static class MossEggTreeMusic
{
    internal const string DefaultTrackFileName = "man.ogg";

    internal const string EasterEggTrackFileName = "deltarune_piano_collections_by_trevor_alan_gomes.ogg";

    private const string RollRngName = "bbt_str_moss_egg_tree_bgm";

    private const int EasterEggChanceDenominator = 6;

    private static IAudioHandle? _activeHandle;

    private static string? _activeTrackPath;

    private static string AudiosDir =>
        Path.Combine(Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? "", "audios");

    private static string DefaultTrackPath => Path.Combine(AudiosDir, DefaultTrackFileName);

    private static string EasterEggTrackPath => Path.Combine(AudiosDir, EasterEggTrackFileName);

    internal static void Register()
    {
        RitsuLibFramework.SubscribeLifecycle<RunEndedEvent>(_ => StopForRunExit(), replayCurrentState: false);
        Preload();
    }

    internal static void Start(RunState? runState)
    {
        var trackPath = ResolveTrackPath(runState);
        if (!File.Exists(trackPath))
        {
            MainFile.Logger.Warn($"MossEggTreeMusic: track not found at {trackPath}");
            return;
        }

        Stop(restoreVanilla: false);
        PauseVanillaRunMusic();
        GameFmod.Studio.StopMusic();

        var debugName = Path.GetFileNameWithoutExtension(trackPath);
        var handle = FmodStudioStreamingFiles.TryCreateStreamingMusicHandle(
            trackPath,
            new AudioPlaybackOptions
            {
                AutoPlay = false,
                UseVanillaRouting = true,
                Scope = AudioLifecycleScope.Room,
                AllowFadeOutOnStop = true,
                DebugName = $"MossEggTree/{debugName}",
            });

        var explicitPlaySucceeded = handle?.TryPlay();
        if (handle is not { IsValid: true } || explicitPlaySucceeded != true)
        {
            MainFile.Logger.Warn($"MossEggTreeMusic: failed to start {trackPath}");
            RestoreVanillaRunMusic();
            return;
        }

        _activeHandle = handle;
        _activeTrackPath = trackPath;
        ApplyMixerVolume();
    }

    internal static void Stop() => Stop(restoreVanilla: true);

    private static void Stop(bool restoreVanilla)
    {
        if (_activeHandle is { IsValid: true })
        {
            _activeHandle.TryStop(allowFadeOut: true);
            _activeHandle.TryRelease();
        }

        _activeHandle = null;

        if (_activeTrackPath is not null && File.Exists(_activeTrackPath))
            FmodStudioStreamingFiles.TryUnloadFile(_activeTrackPath);

        _activeTrackPath = null;

        if (restoreVanilla)
            RestoreVanillaRunMusic();
    }

    internal static void StopForRunExit() => Stop();

    internal static void OnBgmVolumeChanged() => ApplyMixerVolume();

    internal static void OnMasterVolumeChanged() => ApplyMixerVolume();

    /// <summary>
    /// 已锁定钢琴曲 → 固定播放；否则用共享种子 1/6 抽彩蛋（联机一致），抽中则写入跑局锁定。
    /// </summary>
    private static string ResolveTrackPath(RunState? runState)
    {
        if (runState is not null && MossRoomRunState.IsEggTreePianoBgmLocked(runState))
            return PreferExisting(EasterEggTrackPath, DefaultTrackPath);

        if (!RollEasterEgg(runState))
            return PreferExisting(DefaultTrackPath, EasterEggTrackPath);

        if (runState is not null && File.Exists(EasterEggTrackPath))
            MossRoomRunState.LockEggTreePianoBgm(runState);

        return PreferExisting(EasterEggTrackPath, DefaultTrackPath);
    }

    /// <summary>
    /// 与原版跑图 BGM 一样用 <see cref="RunState.Rng"/>.Seed 派生本地 Rng，不推进跑局 RNG，联机同步。
    /// </summary>
    private static bool RollEasterEgg(RunState? runState)
    {
        if (runState is null)
            return false;

        var rollIndex = (uint)MossRoomRunState.GetEggTreeBgmRollIndex(runState);
        var rng = new Rng(runState.Rng.Seed + rollIndex, RollRngName);
        return rng.NextInt(0, EasterEggChanceDenominator) == 0;
    }

    private static string PreferExisting(string preferred, string fallback) =>
        File.Exists(preferred) ? preferred : fallback;

    private static void Preload()
    {
        TryPreload(DefaultTrackPath);
        TryPreload(EasterEggTrackPath);
    }

    private static void TryPreload(string path)
    {
        if (!File.Exists(path))
            return;

        if (!FmodStudioStreamingFiles.TryPreloadAsStreamingMusic(path))
            MainFile.Logger.Warn($"MossEggTreeMusic: failed to preload {path}");
    }

    private static void PauseVanillaRunMusic()
    {
        var controller = NRunMusicController.Instance;
        if (controller == null)
            return;

        var proxy = Traverse.Create(controller).Field<Node>("_proxy").Value;
        proxy?.Call("stop_music");
    }

    private static void RestoreVanillaRunMusic() =>
        NRunMusicController.Instance?.StopCustomMusic();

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
