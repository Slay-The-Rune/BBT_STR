using System.IO;
using Godot;
using STS2RitsuLib.Audio;

namespace BBT_STR.Combat;

/// <summary>
/// 橙魂音效。<c>snd_chargeshot_charge</c> 与黄魂共用同一条循环；
/// 松开冲刺播 <c>snd_explosion_mmx3</c>（音量 0.5，音高 2）。
/// </summary>
internal static class DanmakuOrangeSoulSounds
{
    private const string ChargeLoopFileName = "snd_chargeshot_charge.wav";

    private const string ExplosionFileName = "snd_explosion_mmx3.wav";

    /// <summary>与黄魂同一条素材，在 pitch=1 时的时长（秒）。</summary>
    private const float ChargeLoopClipSeconds = DanmakuYellowSoulSounds.ChargeLoopClipSeconds;

    /// <summary><c>snd_volume(loop, 0.5, 0)</c>。</summary>
    private const float ChargeVolumeScale = 0.5f;

    /// <summary><c>snd_play(snd_explosion_mmx3, 0.5, 2)</c>。</summary>
    private const float ExplosionVolumeScale = 0.5f;

    private const float ExplosionPitch = 2f;

    private const float ChargeCrossfadeSeconds = 0.07f;

    private static IAudioHandle? _chargeCurrent;

    private static IAudioHandle? _chargeNext;

    private static bool _chargeNextAudible;

    private static float _chargeSource;

    private static float _chargePitch = 0.25f;

    private static float _chargeNextStartedAt;

    private static string SoundsDir =>
        Path.Combine(Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? "", "audios", "sounds");

    private static string ChargeLoopPath => Path.Combine(SoundsDir, ChargeLoopFileName);

    private static string ExplosionPath => Path.Combine(SoundsDir, ExplosionFileName);

    internal static void Register()
    {
        TryPreload(ChargeLoopPath, "orange_charge_loop");
        TryPreload(ExplosionPath, "orange_explosion");
    }

    /// <summary>蓄力中每帧推进循环，并跟上脚本里的音高。</summary>
    internal static void TickCharge(float delta, float pitch)
    {
        pitch = Mathf.Clamp(pitch, 0.1f, 1f);
        if (_chargeCurrent is not { IsValid: true })
        {
            Begin(pitch);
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

    internal static void StopCharge()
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
        _chargePitch = 0.25f;
    }

    internal static void PlayExplosion()
    {
        if (!File.Exists(ExplosionPath))
            return;

        var volume = Mathf.Clamp(
            DanmakuCombatSounds.GetEffectiveSfxVolume() * ExplosionVolumeScale,
            0f,
            1f);
        if (!FmodStudioStreamingFiles.TryPlaySoundFile(ExplosionPath, volume, ExplosionPitch))
            MainFile.Logger.Warn($"DanmakuOrangeSoulSounds: failed to play {ExplosionPath}");
    }

    private static void Begin(float pitch)
    {
        StopCharge();
        _chargePitch = Mathf.Clamp(pitch, 0.1f, 1f);
        _chargeCurrent = CreateCharge(_chargePitch, play: true);
        _chargeNext = CreateCharge(_chargePitch, play: false);
        _chargeSource = 0f;
        _chargeNextAudible = false;
    }

    private static float ChargeVolume() =>
        DanmakuCombatSounds.GetEffectiveSfxVolume() * ChargeVolumeScale;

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
                DebugName = "Danmaku/OrangeCharge",
            });

        if (handle is not { IsValid: true })
            return null;

        handle.TrySetPitch(Mathf.Clamp(pitch, 0.1f, 1f));
        handle.TrySetVolume(play ? ChargeVolume() : 0f);
        if (play && handle.TryPlay() != true)
            return null;

        return handle;
    }

    private static void TryPreload(string path, string label)
    {
        if (!File.Exists(path))
        {
            MainFile.Logger.Warn($"DanmakuOrangeSoulSounds: {label} not found at {path}");
            return;
        }

        if (!FmodStudioStreamingFiles.TryPreloadAsSound(path))
            MainFile.Logger.Warn($"DanmakuOrangeSoulSounds: failed to preload {path}");
    }
}
