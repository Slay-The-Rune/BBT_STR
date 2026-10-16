using System.IO;
using Godot;
using STS2RitsuLib.Audio;

namespace BBT_STR.Combat;

/// <summary>
/// 橙魂音效。只播放用户放进约定目录的原作文件，缺文件时跳过并打一行日志。
/// 目录：<c>res://BBT_STR/audios/sounds/&lt;原名&gt;.wav</c> 或 <c>.ogg</c>。
/// 编译后同样会拷到模组目录 <c>audios/sounds/</c>，运行时两处都会找。
/// </summary>
internal static class DanmakuOrangeSoulSounds
{
    internal const string ResourceDirectory = "res://BBT_STR/audios/sounds";

    internal const string DeployDirectoryName = "audios/sounds";

    /// <summary>README 与魂脚本里点名的音效。扩展名由加载处补 <c>.wav</c> / <c>.ogg</c>。</summary>
    internal static readonly string[] CueNames =
    [
        "snd_chargeshot_charge",
        "snd_explosion_mmx3",
        "snd_splash",
        "snd_dash_charge",
        "snd_heavyswing",
        "snd_smallswing",
        "snd_power",
    ];

    private static readonly HashSet<string> LoggedMissing = new();

    private static LoopVoice? _loop;

    private static string DeployDirectory =>
        Path.Combine(Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? "", DeployDirectoryName);

    internal static void BeginChargeLoop()
    {
        // 按下那一帧先把音高设成 0.25、音量 0.5。同一逻辑帧里按住分支会立刻改成爬升公式。
        BeginLoop("snd_chargeshot_charge", 0.5f, 0.25f);
    }

    internal static void SetChargeLoopPitch(float chargeTimer)
    {
        var pitch = Mathf.Min(0.5f + chargeTimer * 0.05f, 1f);
        _loop?.SetPitch(pitch);
    }

    internal static void StopChargeLoop() => StopLoop();

    /// <summary><c>snd_play(snd_explosion_mmx3, volume, pitch)</c>。松开是 0.5 / 2；未在滚屏时再播一次 1 / 1。</summary>
    internal static void PlayExplosionMmx3(float volume, float pitch) =>
        Play("snd_explosion_mmx3", volume, pitch);

    /// <summary>跳板落地 <c>snd_play(snd_splash, 0.5)</c>。</summary>
    internal static void PlaySplash() => Play("snd_splash", 0.5f, 1f);

    /// <summary>
    /// <c>color == 2</c> 按下确认：<c>snd_loop(snd_dash_charge)</c>，音量当帧 0，20 帧内收到 0.25。
    /// 本魂模式不走 color 2，调用留在这里，触发见 PR。
    /// </summary>
    internal static void BeginColor2DashCharge() => BeginLoop("snd_dash_charge", 0f, 1f);

    internal static void TickColor2DashCharge(float dashCharge, float dashMax, float volume)
    {
        var pitch = dashMax <= 0.0001f ? 0f : dashCharge / dashMax;
        _loop?.SetPitch(pitch);
        _loop?.SetVolume(volume);
    }

    internal static void StopColor2DashCharge() => StopLoop();

    /// <summary>蓄力超过 <c>dash_max * 0.7</c> 播 <c>snd_heavyswing</c>，否则 <c>snd_smallswing</c>。默认音量 1、音高 1。</summary>
    internal static void PlayColor2Release(float dashCharge, float dashMax)
    {
        StopColor2DashCharge();
        if (dashCharge > dashMax * 0.7f)
            Play("snd_heavyswing", 1f, 1f);
        else
            Play("snd_smallswing", 1f, 1f);
    }

    /// <summary>帮助花 <c>snd_play(snd_power)</c>。</summary>
    internal static void PlayPower() => Play("snd_power", 1f, 1f);

    private static void BeginLoop(string name, float scriptVolume, float pitch)
    {
        StopLoop();
        _loop = LoopVoice.TryStart(name, scriptVolume, pitch);
    }

    private static void StopLoop()
    {
        _loop?.Stop();
        _loop = null;
    }

    private static void Play(string name, float scriptVolume, float pitch)
    {
        if (LoopVoice.TryPlayOneShot(name, scriptVolume, pitch))
            return;

        LogMissing(name);
    }

    private static float MixerVolume(float scriptVolume) =>
        Mathf.Clamp(DanmakuCombatSounds.GetEffectiveSfxVolume() * Mathf.Max(0f, scriptVolume), 0f, 1f);

    private static void LogMissing(string name)
    {
        if (!LoggedMissing.Add(name))
            return;

        MainFile.Logger.Info(
            $"DanmakuOrangeSoulSounds: skip {name} (place {name}.wav or {name}.ogg in {ResourceDirectory} or {DeployDirectory})");
    }

    private static bool TryResolve(string name, out string? diskPath, out string? resourcePath)
    {
        diskPath = null;
        resourcePath = null;
        foreach (var ext in new[] { ".wav", ".ogg" })
        {
            var disk = Path.Combine(DeployDirectory, name + ext);
            if (File.Exists(disk))
            {
                diskPath = disk;
                return true;
            }

            var res = $"{ResourceDirectory}/{name}{ext}";
            if (ResourceLoader.Exists(res))
            {
                resourcePath = res;
                return true;
            }
        }

        return false;
    }

    private sealed class LoopVoice
    {
        private IAudioHandle? _fmod;

        private AudioStreamPlayer? _player;

        private bool _looping;

        internal static LoopVoice? TryStart(string name, float scriptVolume, float pitch)
        {
            var voice = new LoopVoice();
            if (!voice.Start(name, scriptVolume, pitch, loop: true))
                return null;

            return voice;
        }

        internal static bool TryPlayOneShot(string name, float scriptVolume, float pitch)
        {
            if (!TryResolve(name, out var disk, out var resource))
                return false;

            if (disk != null)
            {
                var volume = MixerVolume(scriptVolume);
                return FmodStudioStreamingFiles.TryPlaySoundFile(disk, volume, pitch);
            }

            var player = CreatePlayer(resource!, scriptVolume, pitch, loop: false);
            return player != null;
        }

        internal void SetPitch(float pitch)
        {
            _fmod?.TrySetPitch(pitch);
            if (_player != null && GodotObject.IsInstanceValid(_player))
                _player.PitchScale = Mathf.Max(0.01f, pitch);
        }

        internal void SetVolume(float scriptVolume)
        {
            var volume = MixerVolume(scriptVolume);
            _fmod?.TrySetVolume(volume);
            if (_player != null && GodotObject.IsInstanceValid(_player))
                _player.VolumeDb = volume <= 0.0001f ? -80f : Mathf.LinearToDb(volume);
        }

        internal void Stop()
        {
            _looping = false;
            _fmod?.TryStop(allowFadeOut: false);
            _fmod = null;
            if (_player != null && GodotObject.IsInstanceValid(_player))
            {
                _player.Stop();
                _player.QueueFree();
            }

            _player = null;
        }

        private bool Start(string name, float scriptVolume, float pitch, bool loop)
        {
            if (!TryResolve(name, out var disk, out var resource))
            {
                LogMissing(name);
                return false;
            }

            if (disk != null)
            {
                var handle = FmodStudioStreamingFiles.TryCreateSoundHandle(
                    disk,
                    new AudioPlaybackOptions
                    {
                        Volume = MixerVolume(scriptVolume),
                        Pitch = Mathf.Max(0.01f, pitch),
                        AutoPlay = false,
                        UseVanillaRouting = true,
                        UsesLoopParameter = loop,
                        Scope = AudioLifecycleScope.Manual,
                        AllowFadeOutOnStop = false,
                        DebugName = "Danmaku/Orange/" + name,
                    });

                if (handle is { IsValid: true } && handle.TryPlay() == true)
                {
                    handle.TrySetPitch(Mathf.Max(0.01f, pitch));
                    handle.TrySetVolume(MixerVolume(scriptVolume));
                    _fmod = handle;
                    _looping = loop;
                    return true;
                }
            }

            if (resource == null)
            {
                LogMissing(name);
                return false;
            }

            _player = CreatePlayer(resource, scriptVolume, pitch, loop);
            _looping = loop && _player != null;
            return _player != null;
        }

        private static AudioStreamPlayer? CreatePlayer(string resourcePath, float scriptVolume, float pitch, bool loop)
        {
            var stream = GD.Load<AudioStream>(resourcePath);
            if (stream == null)
                return null;

            if (stream is AudioStreamWav wav)
            {
                wav.LoopMode = loop
                    ? AudioStreamWav.LoopModeEnum.Forward
                    : AudioStreamWav.LoopModeEnum.Disabled;
            }
            else if (stream is AudioStreamOggVorbis ogg)
            {
                ogg.Loop = loop;
            }

            var tree = Engine.GetMainLoop() as SceneTree;
            if (tree?.Root == null)
                return null;

            var volume = MixerVolume(scriptVolume);
            var player = new AudioStreamPlayer
            {
                Name = "OrangeSoulSfx",
                Stream = stream,
                PitchScale = Mathf.Max(0.01f, pitch),
                VolumeDb = volume <= 0.0001f ? -80f : Mathf.LinearToDb(volume),
                Bus = "Master",
            };
            tree.Root.AddChild(player);
            if (!loop)
            {
                player.Finished += () =>
                {
                    if (GodotObject.IsInstanceValid(player))
                        player.QueueFree();
                };
            }

            player.Play();
            return player;
        }
    }
}
