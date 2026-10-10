using System.IO;
using STS2RitsuLib.Audio;

namespace BBT_STR.Combat;

/// <summary>青色时停音效（JoJo 风）。</summary>
internal static class DanmakuTimeStopSounds
{
    private const string TimeStopFileName = "time-stop-jojo.mp3";

    private static string SoundsDir =>
        Path.Combine(Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? "", "audios", "sounds");

    private static string TimeStopPath => Path.Combine(SoundsDir, TimeStopFileName);

    internal static void Register() => TryPreload(TimeStopPath, "time-stop-jojo");

    internal static void PlayTimeStop() => PlayOneShot(TimeStopPath);

    private static void PlayOneShot(string path)
    {
        if (!File.Exists(path))
            return;

        if (!FmodStudioStreamingFiles.TryPlaySoundFile(path, DanmakuCombatSounds.GetEffectiveSfxVolume(), 1f))
            MainFile.Logger.Warn($"DanmakuTimeStopSounds: failed to play {path}");
    }

    private static void TryPreload(string path, string label)
    {
        if (!File.Exists(path))
        {
            MainFile.Logger.Warn($"DanmakuTimeStopSounds: {label} not found at {path}");
            return;
        }

        if (!FmodStudioStreamingFiles.TryPreloadAsSound(path))
            MainFile.Logger.Warn($"DanmakuTimeStopSounds: failed to preload {path}");
    }
}
