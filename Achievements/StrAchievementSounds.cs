using System.IO;
using BBT_STR.Combat;
using STS2RitsuLib.Audio;

namespace BBT_STR.Achievements;

internal static class StrAchievementSounds
{
    private const string UnlockFileName = "achievements.wav";

    private static string UnlockPath =>
        Path.Combine(
            Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? "",
            "audios",
            "sounds",
            UnlockFileName);

    internal static void Register()
    {
        if (!File.Exists(UnlockPath))
        {
            MainFile.Logger.Warn($"BBT_STR achievements: unlock sfx missing at {UnlockPath}");
            return;
        }

        if (!FmodStudioStreamingFiles.TryPreloadAsSound(UnlockPath))
            MainFile.Logger.Warn($"BBT_STR achievements: failed to preload {UnlockPath}");
    }

    internal static void PlayUnlock()
    {
        if (!File.Exists(UnlockPath))
        {
            MainFile.Logger.Warn($"BBT_STR achievements: unlock sfx missing at {UnlockPath}");
            return;
        }

        if (!FmodStudioStreamingFiles.TryPlaySoundFile(
                UnlockPath,
                DanmakuCombatSounds.GetEffectiveSfxVolume(),
                1f))
        {
            MainFile.Logger.Warn($"BBT_STR achievements: failed to play {UnlockPath}");
        }
    }
}
