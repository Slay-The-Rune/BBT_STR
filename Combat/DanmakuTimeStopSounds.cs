using System.IO;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Saves;

namespace BBT_STR.Combat;

internal static class DanmakuTimeStopSounds
{
    private static readonly string DirectoryPath = Path.Combine(
        Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? "", "audios", "sounds");
    private static readonly float[] Pitches = [1, 1.12246f, 1.25992f, 1.49831f, 1.68179f, 2, 2.24492f];
    private static bool _duck;
    private static float? _slider;
    private static string Clip(string name) => Path.Combine(DirectoryPath, "cyan_" + name + ".wav");

    internal static void Register()
    {
        foreach (var name in new[] { "draw", "cut", "link", "eight", "thaw", "pearl" })
            StrAudio.Preload(Clip(name));
    }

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
        Play("draw", 0.90f);
    }

    internal static void End(bool cancelled)
    {
        if (!SoulSimulation.IsPractice && _duck)
        {
            _duck = false;
            NAudioManager.Instance?.SetBgmVol(_slider ?? SaveManager.Instance.SettingsSave.VolumeBgm);
        }
        if (!cancelled) Play("thaw", 0.58f);
    }

    internal static void Cut() => Play("cut", 0.78f);
    internal static void Pearl(float pitch) => Play("pearl", 0.52f, pitch);
    internal static void Hit(int level, bool eight)
    {
        if (eight) Play("eight", 0.83f);
        else Play("link", 0.72f, Pitches[Math.Clamp(level - 1, 0, Pitches.Length - 1)]);
    }
    private static void Play(string name, float gain, float pitch = 1) =>
        DanmakuCombatSounds.PlaySound(Clip(name), pitch, gain);
}
