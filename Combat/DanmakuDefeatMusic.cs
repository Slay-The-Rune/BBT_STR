using System.IO;

namespace BBT_STR.Combat;

/// <summary>
/// 弹幕致死决策界面播放 <c>AUDIO_DEFEAT.ogg</c>，替代原版战败 BGM。
/// </summary>
internal static class DanmakuDefeatMusic
{
    private const string TrackFileName = "AUDIO_DEFEAT.ogg";

    private static StrAudio.Voice? _activeHandle;

    private static string LooseTrackPath =>
        Path.Combine(Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? "", "audios", TrackFileName);

    internal static void Register() => StrAudio.Preload(LooseTrackPath, loop: true);

    internal static void Start()
    {
        Stop();
        _activeHandle = StrAudio.Play(LooseTrackPath, loop: true, music: true);
    }

    internal static void Stop()
    {
        _activeHandle?.Stop(fade: true);
        _activeHandle = null;
    }
}
