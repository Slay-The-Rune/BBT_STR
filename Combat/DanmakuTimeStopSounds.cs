using System.IO;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Saves;

namespace BBT_STR.Combat;

internal static class DanmakuTimeStopSounds
{
    private static readonly string DirectoryPath = Path.Combine(
        Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? "", "audios", "sounds");
    private static readonly string OriginalStop = Path.Combine(DirectoryPath, "time-stop-jojo.mp3");
    private static readonly Dictionary<string, string> Clips = CyanSoundCues.Files.ToDictionary(
        name => name, name => Path.Combine(DirectoryPath, name));
    private static bool _duck;
    private static float? _slider;
    internal static void Register()
    {
        StrAudio.Preload(OriginalStop);
        foreach (var path in Clips.Values) StrAudio.Preload(path);
    }

    internal static StrAudio.Voice? Play(string name, float gain) =>
        DanmakuCombatSounds.PlaySound(Clips[name], volumeMultiplier: gain);

    // Observe the user's unmodified slider, including changes made during the stop.
    // The game squares it before sending it to FMOD. Do not edit the settings save.
    internal static void Mix(ref float slider)
    {
        _slider = slider;
        if (_duck) slider *= 0.52f;
    }

    internal static void Begin()
    {
        if (!SoulSimulation.IsPractice)
        {
            _duck = true;
            NAudioManager.Instance?.SetBgmVol(_slider ?? SaveManager.Instance.SettingsSave.VolumeBgm);
        }
        DanmakuCombatSounds.PlaySound(OriginalStop);
    }

    internal static void End()
    {
        if (!SoulSimulation.IsPractice && _duck)
        {
            _duck = false;
            NAudioManager.Instance?.SetBgmVol(_slider ?? SaveManager.Instance.SettingsSave.VolumeBgm);
        }
    }
}
