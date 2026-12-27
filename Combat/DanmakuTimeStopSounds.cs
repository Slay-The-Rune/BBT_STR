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
    private static bool _duck, _preserveAttack;
    private static float _gain;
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
        if (_duck) slider *= _gain;
    }

    internal static void Begin(bool preserveAttack = false)
    {
        if (!SoulSimulation.IsPractice)
        {
            _duck = true;
            _preserveAttack = preserveAttack;
            _gain = preserveAttack ? 1 : .52f;
            if (!preserveAttack) ApplyMix();
        }
        DanmakuCombatSounds.PlaySound(OriginalStop);
    }

    internal static void TickIntro(float elapsed)
    {
        if (!_duck || !_preserveAttack) return;
        float gain = Patterns.KnowledgeCadence.MusicGain(elapsed);
        if (gain == _gain) return;
        _gain = gain;
        ApplyMix();
    }

    private static void ApplyMix() =>
        NAudioManager.Instance?.SetBgmVol(_slider ?? SaveManager.Instance.SettingsSave.VolumeBgm);

    internal static void End()
    {
        if (!SoulSimulation.IsPractice && _duck)
        {
            _duck = _preserveAttack = false;
            ApplyMix();
        }
    }
}
