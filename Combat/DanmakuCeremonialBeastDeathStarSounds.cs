using System.IO;
using Godot;
using STS2RitsuLib.Audio;

namespace BBT_STR.Combat;

/// <summary>
/// Death-star feint SFX: spawn 164 on emerge, fly 165 (RTL-swapped) on Arm/launch.
/// Files live under mods/BBT_STR/audios/sounds/; FMOD one-shots like tutorial/blue.
/// </summary>
internal static class DanmakuCeremonialBeastDeathStarSounds
{
    private const string SpawnFileName = "ceremonial_beast_star_spawn_164.wav";
    private const string FlyFileName = "ceremonial_beast_star_fly_165_rtl.wav";

    private const float SpawnVolume = 0.78f;
    private const float FlyVolume = 0.72f;

    private static string SoundsDir =>
        Path.Combine(Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? "", "audios", "sounds");

    private static string SpawnPath => Path.Combine(SoundsDir, SpawnFileName);
    private static string FlyPath => Path.Combine(SoundsDir, FlyFileName);

    internal static void Register()
    {
        TryPreload(SpawnPath, "ceremonial_beast_star_spawn_164");
        TryPreload(FlyPath, "ceremonial_beast_star_fly_165_rtl");
    }

    /// <summary>One-shot when a star blooms out of the deer (emerge mid-burst).</summary>
    internal static void PlaySpawn() => Play(SpawnPath, SpawnVolume, 1f);

    /// <summary>One-shot when that star Arms / begins seek flight (RTL pan already in file).</summary>
    internal static void PlayFly() => Play(FlyPath, FlyVolume, 1f);

    private static void Play(string path, float volumeMultiplier, float pitch)
    {
        if (!File.Exists(path))
            return;

        var volume = Mathf.Clamp(DanmakuCombatSounds.GetEffectiveSfxVolume() * volumeMultiplier, 0f, 1f);
        if (!FmodStudioStreamingFiles.TryPlaySoundFile(path, volume, pitch))
            MainFile.Logger.Warn($"DanmakuCeremonialBeastDeathStarSounds: failed to play {path}");
    }

    private static void TryPreload(string path, string label)
    {
        if (!File.Exists(path))
        {
            MainFile.Logger.Warn($"DanmakuCeremonialBeastDeathStarSounds: {label} not found at {path}");
            return;
        }

        if (!FmodStudioStreamingFiles.TryPreloadAsSound(path))
            MainFile.Logger.Warn($"DanmakuCeremonialBeastDeathStarSounds: failed to preload {path}");
    }
}
