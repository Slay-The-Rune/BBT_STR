using System.IO;
using BBT_STR.Combat;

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

    internal static void Register() => StrAudio.Preload(UnlockPath);

    internal static void PlayUnlock() => StrAudio.Play(UnlockPath);
}
