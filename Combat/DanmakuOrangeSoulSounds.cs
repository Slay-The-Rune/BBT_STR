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

    private static ChargeLoop? _charge;

    private static string DeployDirectory =>
        Path.Combine(Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? "", DeployDirectoryName);

    internal static void BeginChargeLoop()
    {
        // 按下那一帧先把音高设成 0.25、音量 0.5。同一逻辑帧里按住分支会立刻改成爬升公式。
        StopChargeLoop();
        _charge = ChargeLoop.TryStart(0.5f, 0.25f);
    }

    internal static void SetChargeLoopPitch(float chargeTimer)
    {
        var pitch = Mathf.Min(0.5f + chargeTimer * 0.05f, 1f);
        _charge?.SetPitch(pitch);
    }

    /// <summary>蓄力循环不靠 wav 自带循环点，按播放进度自己接上下一段。</summary>
    internal static void TickChargeLoop(float delta) => _charge?.Tick(delta);

    internal static void StopChargeLoop()
    {
        _charge?.Stop();
        _charge = null;
    }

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

    /// <summary>按原名播一次 <c>audios/sounds</c> 里的音效，缺文件时跳过。给借用这套目录的招式用。</summary>
    internal static void PlayCue(string name, float volume, float pitch) => Play(name, volume, pitch);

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
    }

    private static AudioStreamPlayer? CreatePlayer(string resourcePath, float scriptVolume, float pitch, bool loop)
    {
        var loaded = GD.Load<AudioStream>(resourcePath);
        if (loaded == null)
            return null;

        // 缓存资源是共用的。改原件的 LoopMode 会波及黄魂等同名 wav，而且 loop_end 仍是 0 时根本不循环。
        var stream = loaded.Duplicate() as AudioStream;
        if (stream == null)
            return null;

        if (stream is AudioStreamWav wav)
            ConfigureWavLoop(wav, loop);
        else if (stream is AudioStreamOggVorbis ogg)
            ogg.Loop = loop;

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

    /// <summary>
    /// 复制出来的 wav 才改循环。原作这支没有 smpl 循环点，<c>loop_end</c> 默认 0，只设 LoopMode 也不会循环。
    /// </summary>
    private static void ConfigureWavLoop(AudioStreamWav wav, bool loop)
    {
        if (!loop)
        {
            wav.LoopMode = AudioStreamWav.LoopModeEnum.Disabled;
            return;
        }

        wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
        wav.LoopBegin = 0;
        var frames = 1;
        if (wav.MixRate > 0)
        {
            var seconds = wav.GetLength();
            if (seconds > 0d)
                frames = Mathf.Max(1, Mathf.RoundToInt((float)seconds * wav.MixRate));
        }

        if (frames <= 1 && wav.Data.Length > 0 && wav.Format != AudioStreamWav.FormatEnum.ImaAdpcm)
        {
            var channels = wav.Stereo ? 2 : 1;
            var bytesPerSample = wav.Format == AudioStreamWav.FormatEnum.Format8Bits ? 1 : 2;
            frames = Mathf.Max(1, wav.Data.Length / (bytesPerSample * channels));
        }

        wav.LoopEnd = frames;
    }

    private static bool TryReadWavDuration(string path, out float seconds)
    {
        seconds = 0f;
        try
        {
            using var stream = File.OpenRead(path);
            using var reader = new BinaryReader(stream);
            if (reader.ReadUInt32() != 0x46464952)
                return false;

            reader.ReadUInt32();
            if (reader.ReadUInt32() != 0x45564157)
                return false;

            var channels = 0;
            var rate = 0;
            var bits = 0;
            while (stream.Position + 8 <= stream.Length)
            {
                var id = reader.ReadUInt32();
                var size = reader.ReadInt32();
                if (id == 0x20746D66)
                {
                    var format = reader.ReadInt16();
                    channels = reader.ReadInt16();
                    rate = reader.ReadInt32();
                    reader.ReadInt32();
                    reader.ReadInt16();
                    bits = reader.ReadInt16();
                    if (size > 16)
                        reader.ReadBytes(size - 16);
                    if (format != 1)
                        return false;
                }
                else if (id == 0x61746164)
                {
                    if (rate <= 0 || channels <= 0 || bits < 8)
                        return false;

                    var frames = size / (channels * (bits / 8));
                    if (frames <= 0)
                        return false;

                    seconds = frames / (float)rate;
                    return true;
                }
                else
                {
                    if (size < 0 || stream.Position + size > stream.Length)
                        return false;

                    reader.ReadBytes(size);
                }
            }
        }
        catch (Exception)
        {
            return false;
        }

        return false;
    }

    /// <summary>
    /// <c>snd_chargeshot_charge</c> 没有循环点。FMOD 播磁盘文件时不会自己回头，
    /// 按住超过大约 1.3 秒（音高升高后更短）就会停。这里按采样长度自己接上下一段，不改共享资源。
    /// Godot 回退则用复制出的流，并把 <c>loop_end</c> 设成采样帧数。
    /// </summary>
    private sealed class ChargeLoop
    {
        private const float FallbackClipSeconds = 1.3093197f;

        private const float CrossfadeSeconds = 0.07f;

        private const string CueName = "snd_chargeshot_charge";

        private IAudioHandle? _current;

        private IAudioHandle? _next;

        private AudioStreamPlayer? _player;

        private float _pitch;

        private float _scriptVolume;

        private float _source;

        private float _clip = FallbackClipSeconds;

        private bool _nextAudible;

        private float _nextStartedAt;

        private string? _disk;

        internal static ChargeLoop? TryStart(float scriptVolume, float pitch)
        {
            var loop = new ChargeLoop
            {
                _pitch = Mathf.Max(0.01f, pitch),
                _scriptVolume = scriptVolume,
            };
            return loop.Start() ? loop : null;
        }

        internal void SetPitch(float pitch)
        {
            _pitch = Mathf.Max(0.01f, pitch);
            _current?.TrySetPitch(_pitch);
            _next?.TrySetPitch(_pitch);
            if (_player != null && GodotObject.IsInstanceValid(_player))
                _player.PitchScale = _pitch;
        }

        internal void Tick(float delta)
        {
            if (_player != null)
                return;

            // Match yellow: if current died, fully stop the bed before restarting.
            // Otherwise a still-playing _next was orphaned and layered under a new current.
            if (_current is not { IsValid: true })
            {
                if (_nextAudible)
                    _next?.TryStop(allowFadeOut: false);
                else
                    _next?.TryRelease();

                _current = null;
                _next = null;
                _nextAudible = false;
                _current = CreateFmod(play: true);
                _next = CreateFmod(play: false);
                _source = 0f;
                return;
            }

            _source += Mathf.Clamp(delta, 0f, 0.1f) * _pitch;
            var window = CrossfadeSeconds * _pitch;
            var volume = MixerVolume(_scriptVolume);
            if (!_nextAudible && _source >= _clip - window)
            {
                _next ??= CreateFmod(play: false);
                _next?.TrySetPitch(_pitch);
                _next?.TrySetVolume(0f);
                if (_next?.TryPlay() == true)
                {
                    _nextAudible = true;
                    _nextStartedAt = _source;
                }
            }

            if (_nextAudible && _next is { IsValid: true })
            {
                var blend = Mathf.Clamp((_source - _nextStartedAt) / Mathf.Max(window, 0.001f), 0f, 1f);
                _current.TrySetVolume(volume * (1f - blend));
                _next.TrySetVolume(volume * blend);
            }

            if (_source < _clip)
                return;

            if (!_nextAudible || _next is not { IsValid: true })
            {
                _current.TryStop(allowFadeOut: false);
                _current = CreateFmod(play: true);
                _next = CreateFmod(play: false);
                _source = 0f;
                _nextAudible = false;
                return;
            }

            _current.TryStop(allowFadeOut: false);
            _current = _next;
            _current.TrySetVolume(volume);
            _current.TrySetPitch(_pitch);
            _source = Mathf.Max(0f, _source - _nextStartedAt);
            _next = CreateFmod(play: false);
            _nextAudible = false;
        }

        internal void Stop()
        {
            _current?.TryStop(allowFadeOut: false);
            if (_nextAudible)
                _next?.TryStop(allowFadeOut: false);
            else
                _next?.TryRelease();

            _current = null;
            _next = null;
            _nextAudible = false;
            if (_player != null && GodotObject.IsInstanceValid(_player))
            {
                _player.Stop();
                _player.QueueFree();
            }

            _player = null;
        }

        private bool Start()
        {
            if (!TryResolve(CueName, out var disk, out var resource))
            {
                LogMissing(CueName);
                return false;
            }

            if (disk != null && TryReadWavDuration(disk, out var seconds))
                _clip = seconds;

            if (disk != null)
            {
                _disk = disk;
                _current = CreateFmod(play: true);
                if (_current is { IsValid: true })
                {
                    _next = CreateFmod(play: false);
                    return true;
                }
            }

            if (resource == null)
            {
                LogMissing(CueName);
                return false;
            }

            _player = CreatePlayer(resource, _scriptVolume, _pitch, loop: true);
            return _player != null;
        }

        private IAudioHandle? CreateFmod(bool play)
        {
            if (_disk == null)
                return null;

            var volume = play ? MixerVolume(_scriptVolume) : 0f;
            var handle = FmodStudioStreamingFiles.TryCreateSoundHandle(
                _disk,
                new AudioPlaybackOptions
                {
                    Volume = volume,
                    Pitch = _pitch,
                    AutoPlay = false,
                    UseVanillaRouting = true,
                    Scope = AudioLifecycleScope.Manual,
                    AllowFadeOutOnStop = false,
                    DebugName = "Danmaku/OrangeCharge",
                });

            if (handle is not { IsValid: true })
                return null;

            handle.TrySetPitch(_pitch);
            handle.TrySetVolume(volume);
            if (play && handle.TryPlay() != true)
                return null;

            return handle;
        }
    }
}
