using System.IO;
using BBT_STR.Combat;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;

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

    private static StrAudio.Voice? _activeHandle;

    private static string AudiosDir =>
        Path.Combine(Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? "", "audios");

    private static string DefaultTrackPath => Path.Combine(AudiosDir, DefaultTrackFileName);

    private static string EasterEggTrackPath => Path.Combine(AudiosDir, EasterEggTrackFileName);

    internal static void Register()
    {
        StrAudio.Preload(DefaultTrackPath, loop: true);
        StrAudio.Preload(EasterEggTrackPath, loop: true);
    }

    internal static void Start(RunState? runState)
    {
        var path = ResolveTrackPath(runState);
        var voice = StrAudio.Play(path, loop: true, music: true);
        if (voice == null)
            return;

        _activeHandle?.Stop();
        _activeHandle = voice;
        PauseVanillaRunMusic();
        NAudioManager.Instance?.StopMusic();
    }

    internal static void Stop()
    {
        if (_activeHandle == null)
            return;

        _activeHandle.Stop(fade: true);
        _activeHandle = null;
        RestoreVanillaRunMusic();
    }

    internal static void StopForRunExit()
    {
        _activeHandle?.Stop();
        _activeHandle = null;
    }

    /// <summary>
    /// 已锁定钢琴曲 → 固定播放；否则用共享种子 1/6 抽彩蛋（联机一致），抽中则写入跑局锁定。
    /// </summary>
    private static string ResolveTrackPath(RunState? runState)
    {
        if (runState is not null && MossRoomRunState.IsEggTreePianoBgmLocked(runState))
            return PreferExisting(EasterEggTrackPath, DefaultTrackPath);

        if (!RollEasterEgg(runState))
            return PreferExisting(DefaultTrackPath, EasterEggTrackPath);

        if (runState is not null && StrAudio.Available(EasterEggTrackPath))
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
        StrAudio.Available(preferred) ? preferred : fallback;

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
}
