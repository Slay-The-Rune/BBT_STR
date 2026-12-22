using System.IO;

namespace BBT_STR.Combat;

/// <summary>
/// Death-star feint SFX: spawn 164 on emerge, fly 165 (RTL-swapped) on Arm/launch.
/// Files live under mods/BBT_STR/audios/sounds/.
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
        StrAudio.Preload(SpawnPath);
        StrAudio.Preload(FlyPath);
    }

    /// <summary>One-shot when a star blooms out of the deer (emerge mid-burst).</summary>
    internal static void PlaySpawn() => Play(SpawnPath, SpawnVolume, 1f);

    /// <summary>One-shot when that star Arms / begins seek flight (RTL pan already in file).</summary>
    internal static void PlayFly() => Play(FlyPath, FlyVolume, 1f);

    private static void Play(string path, float volumeMultiplier, float pitch) =>
        StrAudio.Play(path, volumeMultiplier, pitch);
}
