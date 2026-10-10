using System.IO;
using Godot;
using STS2RitsuLib.Audio;

namespace BBT_STR.Combat;

/// <summary>黄魂射击音效。</summary>
internal static class DanmakuYellowSoulSounds
{
    private const string HeartShotFileName = "snd_heartshot_dr_b.wav";

    private const string ChargeLoopFileName = "snd_chargeshot_charge.wav";

    private const string ChargeFireFileName = "snd_chargeshot_fire.wav";

    /// <summary><c>snd_chargeshot_charge.wav</c> 在 pitch=1 时的时长（秒）。</summary>
    internal const float ChargeLoopClipSeconds = 1.3093f;

    private const float ChargeLoopVolumeScale = 0.3f;

    /// <summary>接缝处用真实时间叠一段，盖住重启空隙和波形切口。</summary>
    private const float ChargeCrossfadeSeconds = 0.07f;

    private static IAudioHandle? _chargeCurrent;

    private static IAudioHandle? _chargeNext;

    private static bool _chargeNextAudible;

    private static float _chargeSource;

    private static float _chargePitch = 0.1f;

    private static float _chargeNextStartedAt;

    private static string SoundsDir =>
        Path.Combine(Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? "", "audios", "sounds");

    private static string HeartShotPath => Path.Combine(SoundsDir, HeartShotFileName);

    private static string ChargeLoopPath => Path.Combine(SoundsDir, ChargeLoopFileName);

    private static string ChargeFirePath => Path.Combine(SoundsDir, ChargeFireFileName);

    internal static void Register()
    {
        TryPreload(HeartShotPath, "yellow_heartshot");
        TryPreload(ChargeLoopPath, "yellow_charge_loop");
        TryPreload(ChargeFirePath, "yellow_charge_fire");
    }

    internal static void PlayHeartShot() => PlayOneShot(HeartShotPath);

    internal static void PlayChargeFire() => PlayOneShot(ChargeFirePath);

    /// <summary>开始蓄力底噪。下一段会提前备好，接缝处交叉淡入。</summary>
    internal static void BeginChargeBed(float pitch)
    {
        StopChargeBed();
        _chargePitch = Mathf.Clamp(pitch, 0.1f, 1f);
        _chargeCurrent = CreateCharge(_chargePitch, play: true);
        _chargeNext = CreateCharge(_chargePitch, play: false);
        _chargeSource = 0f;
        _chargeNextAudible = false;
    }

    internal static void TickChargeBed(float delta, float pitch)
    {
        pitch = Mathf.Clamp(pitch, 0.1f, 1f);
        if (_chargeCurrent is not { IsValid: true })
        {
            BeginChargeBed(pitch);
            return;
        }

        if (!Mathf.IsEqualApprox(pitch, _chargePitch))
        {
            _chargePitch = pitch;
            _chargeCurrent.TrySetPitch(pitch);
            _chargeNext?.TrySetPitch(pitch);
        }

        _chargeSource += delta * pitch;
        var clip = ChargeLoopClipSeconds;
        var window = ChargeCrossfadeSeconds * pitch;
        var volume = ChargeVolume();

        if (!_chargeNextAudible && _chargeSource >= clip - window)
        {
            if (_chargeNext is not { IsValid: true })
                _chargeNext = CreateCharge(pitch, play: false);

            _chargeNext?.TrySetPitch(pitch);
            _chargeNext?.TrySetVolume(0f);
            if (_chargeNext?.TryPlay() == true)
            {
                _chargeNextAudible = true;
                _chargeNextStartedAt = _chargeSource;
            }
        }

        if (_chargeNextAudible)
        {
            var u = Mathf.Clamp((_chargeSource - _chargeNextStartedAt) / Mathf.Max(window, 0.001f), 0f, 1f);
            _chargeCurrent.TrySetVolume(volume * (1f - u));
            _chargeNext?.TrySetVolume(volume * u);
        }

        if (_chargeSource < clip)
            return;

        if (!_chargeNextAudible || _chargeNext is not { IsValid: true })
        {
            _chargeCurrent.TryStop(allowFadeOut: false);
            _chargeCurrent = CreateCharge(pitch, play: true);
            _chargeNext = CreateCharge(pitch, play: false);
            _chargeSource = 0f;
            _chargeNextAudible = false;
            return;
        }

        _chargeCurrent.TryStop(allowFadeOut: false);
        _chargeCurrent = _chargeNext;
        _chargeCurrent.TrySetVolume(volume);
        _chargeCurrent.TrySetPitch(pitch);
        _chargeSource = Mathf.Max(0f, _chargeSource - _chargeNextStartedAt);
        _chargeNext = CreateCharge(pitch, play: false);
        _chargeNextAudible = false;
    }

    internal static void StopChargeBed()
    {
        _chargeCurrent?.TryStop(allowFadeOut: true);
        if (_chargeNextAudible)
            _chargeNext?.TryStop(allowFadeOut: false);
        else
            _chargeNext?.TryRelease();

        _chargeCurrent = null;
        _chargeNext = null;
        _chargeNextAudible = false;
        _chargeSource = 0f;
        _chargePitch = 0.1f;
    }

    private static float ChargeVolume() =>
        DanmakuCombatSounds.GetEffectiveSfxVolume() * ChargeLoopVolumeScale;

    private static IAudioHandle? CreateCharge(float pitch, bool play)
    {
        if (!File.Exists(ChargeLoopPath))
            return null;

        var handle = FmodStudioStreamingFiles.TryCreateSoundHandle(
            ChargeLoopPath,
            new AudioPlaybackOptions
            {
                Volume = play ? ChargeVolume() : 0f,
                Pitch = Mathf.Clamp(pitch, 0.1f, 1f),
                AutoPlay = false,
                UseVanillaRouting = true,
                Scope = AudioLifecycleScope.Manual,
                AllowFadeOutOnStop = false,
                DebugName = "Danmaku/YellowCharge",
            });

        if (handle is not { IsValid: true })
            return null;

        handle.TrySetPitch(Mathf.Clamp(pitch, 0.1f, 1f));
        handle.TrySetVolume(play ? ChargeVolume() : 0f);
        if (play && handle.TryPlay() != true)
            return null;

        return handle;
    }

    private static void PlayOneShot(string path)
    {
        if (!File.Exists(path))
            return;

        if (!FmodStudioStreamingFiles.TryPlaySoundFile(path, DanmakuCombatSounds.GetEffectiveSfxVolume(), 1f))
            MainFile.Logger.Warn($"DanmakuYellowSoulSounds: failed to play {path}");
    }

    private static void TryPreload(string path, string label)
    {
        if (!File.Exists(path))
        {
            MainFile.Logger.Warn($"DanmakuYellowSoulSounds: {label} not found at {path}");
            return;
        }

        if (!FmodStudioStreamingFiles.TryPreloadAsSound(path))
            MainFile.Logger.Warn($"DanmakuYellowSoulSounds: failed to preload {path}");
    }
}
