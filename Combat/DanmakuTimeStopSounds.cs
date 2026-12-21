using System.IO;

namespace BBT_STR.Combat;

/// <summary>青色时停音效（JoJo 风）。</summary>
internal static class DanmakuTimeStopSounds
{
    private const string TimeStopFileName = "time-stop-jojo.mp3";

    private static string SoundsDir =>
        Path.Combine(Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? "", "audios", "sounds");

    private static string TimeStopPath => Path.Combine(SoundsDir, TimeStopFileName);

    internal static void Register() => StrAudio.Preload(TimeStopPath);

    internal static void PlayTimeStop() => PlayOneShot(TimeStopPath);

    private static void PlayOneShot(string path) => StrAudio.Play(path);
}
