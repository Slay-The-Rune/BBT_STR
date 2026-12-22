using System.IO;
using Godot;

namespace BBT_STR.Combat;

/// <summary>黄魂射击音效。</summary>
internal static class DanmakuYellowSoulSounds
{
    private const string HeartShotFileName = "snd_heartshot_dr_b.wav";

    private const string ChargeLoopFileName = "snd_chargeshot_charge.wav";

    private const string ChargeFireFileName = "snd_chargeshot_fire.wav";

    private sealed class ChargeChannel
    {
        internal ChargeSound? Voice;
    }

    private static ref ChargeSound? _charge => ref SoulSimulation.State<ChargeChannel>().Voice;

    private static string SoundsDir =>
        Path.Combine(Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? "", "audios", "sounds");

    private static string HeartShotPath => Path.Combine(SoundsDir, HeartShotFileName);

    private static string ChargeLoopPath => Path.Combine(SoundsDir, ChargeLoopFileName);

    private static string ChargeFirePath => Path.Combine(SoundsDir, ChargeFireFileName);

    internal static void Register()
    {
        StrAudio.Preload(HeartShotPath);
        StrAudio.Preload(ChargeLoopPath, loop: true);
        StrAudio.Preload(ChargeFirePath);
    }

    internal static void PlayHeartShot() => StrAudio.Play(HeartShotPath);

    internal static void PlayChargeFire() => StrAudio.Play(ChargeFirePath);

    internal static void BeginChargeBed(float pitch)
    {
        StopChargeBed();
        _charge = new ChargeSound(ChargeLoopPath, 0.3f, Mathf.Clamp(pitch, 0.1f, 1f));
    }

    internal static void TickChargeBed(float delta, float pitch)
    {
        _charge?.SetPitch(Mathf.Clamp(pitch, 0.1f, 1f));
        _charge?.Tick(delta);
    }

    internal static void StopChargeBed()
    {
        _charge?.Stop();
        _charge = null;
    }
}
