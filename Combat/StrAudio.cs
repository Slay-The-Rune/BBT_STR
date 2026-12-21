using System.Buffers.Binary;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Saves;

namespace BBT_STR.Combat;

/// <summary>Game-thread playback. One stream per file and loop mode, one player per audible voice.</summary>
internal static class StrAudio
{
    private static readonly Dictionary<(string Path, bool Loop), AudioStream> Streams = [];
    private static readonly HashSet<Voice> Active = [];
    private static readonly HashSet<string> Reported = [];
    private static Node? _host;
    private static float? _master, _sfx, _music;

    internal static void Register()
    {
        CombatManager.Instance!.CombatEnded += _ =>
        {
            foreach (var voice in Active.Where(v => v.CombatLoop).ToArray())
                voice.Stop();
        };
        // The root may still be adding its children during mod initialization.
        Callable.From(EnsureHost).CallDeferred();
    }

    private static void EnsureHost()
    {
        if (GodotObject.IsInstanceValid(_host) || Engine.GetMainLoop() is not SceneTree tree)
            return;
        _host = new Node { Name = "SlayTheRuneAudio", ProcessMode = Node.ProcessModeEnum.Always };
        tree.Root.AddChild(_host);
    }

    // NAudioManager squares each slider before passing it to FMOD. Godot players
    // bypass those buses, so apply the same gains once, including live previews.
    private static float Square(float value) => value * value;
    private static float Master => _master ?? Square(SaveManager.Instance.SettingsSave.VolumeMaster);
    internal static float SfxVolume => Master * (_sfx ?? Square(SaveManager.Instance.SettingsSave.VolumeSfx));
    private static float MusicVolume => Master * (_music ?? Square(SaveManager.Instance.SettingsSave.VolumeBgm));

    internal static void SetVolumes(float? master = null, float? sfx = null, float? music = null)
    {
        if (master.HasValue) _master = Square(master.Value);
        if (sfx.HasValue) _sfx = Square(sfx.Value);
        if (music.HasValue) _music = Square(music.Value);
        foreach (var voice in Active)
            voice.ApplyVolume();
    }

    internal static void StopAll()
    {
        foreach (var voice in Active.ToArray())
            voice.Stop();
    }

    internal static bool Preload(string path, bool loop = false) => Load(path, loop) != null;

    private static string PackPath(string path)
    {
        var folder = Path.GetFileName(Path.GetDirectoryName(path)) == "sounds" ? "sounds/" : "";
        return $"res://BBT_STR/audios/{folder}{Path.GetFileName(path)}";
    }

    internal static bool Available(string path) =>
        File.Exists(path) || Godot.FileAccess.FileExists(PackPath(path)) || ResourceLoader.Exists(PackPath(path));

    private static AudioStreamWav? LoadWave(string path)
    {
        var bytes = path.StartsWith("res://", StringComparison.Ordinal)
            ? Godot.FileAccess.GetFileAsBytes(path) : File.ReadAllBytes(path);
        // Godot 4.5 rejects WAVE_FORMAT_EXTENSIBLE. The stereo high-five recording
        // is ordinary PCM with an extended header. Only adapt the in-memory format tag.
        if (bytes.Length >= 60 && bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8)
            && bytes.AsSpan(8, 8).SequenceEqual("WAVEfmt "u8)
            && BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(16)) == 40
            && BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(20)) == 0xfffe
            && BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(22)) is 1 or 2
            && new Guid(bytes.AsSpan(44, 16)) == new Guid("00000001-0000-0010-8000-00aa00389b71"))
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(20), 1);
        return AudioStreamWav.LoadFromBuffer(bytes);
    }

    private static AudioStream? Load(string path, bool loop)
    {
        if (Streams.TryGetValue((path, loop), out var cached))
            return cached;

        try
        {
            AudioStream? stream = null;
            var source = File.Exists(path) ? path : PackPath(path);
            if (source == path || Godot.FileAccess.FileExists(source))
            {
                // Some assets are stored as raw files in the PCK (importer="keep").
                stream = Path.GetExtension(path).ToLowerInvariant() switch
                {
                    ".wav" => LoadWave(source),
                    ".ogg" => AudioStreamOggVorbis.LoadFromFile(source),
                    ".mp3" => AudioStreamMP3.LoadFromFile(source),
                    _ => null,
                };
            }
            if (stream == null && ResourceLoader.Exists(PackPath(path)))
                stream = GD.Load<AudioStream>(PackPath(path))?.Duplicate() as AudioStream;

            if (stream == null || stream.GetLength() <= 0)
                throw new InvalidDataException("Missing or empty audio stream");

            switch (stream)
            {
                case AudioStreamWav wav:
                    wav.LoopMode = loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled;
                    if (loop)
                    {
                        wav.LoopBegin = 0;
                        wav.LoopEnd = Math.Max(1, (int)Math.Round(wav.GetLength() * wav.MixRate));
                    }
                    break;
                case AudioStreamOggVorbis ogg:
                    ogg.Loop = loop;
                    break;
                case AudioStreamMP3 mp3:
                    mp3.Loop = loop;
                    break;
            }
            return Streams[(path, loop)] = stream;
        }
        catch (Exception ex)
        {
            if (Reported.Add(path))
                MainFile.Logger.Warn($"StrAudio: failed to preload {path}: {ex.Message}");
            return null;
        }
    }

    internal static Voice? Play(string path, float gain = 1f, float pitch = 1f, bool loop = false, bool music = false)
    {
        if (Load(path, loop) is not { } stream)
            return null;
        EnsureHost();
        if (_host?.IsInsideTree() != true)
            return null;

        var player = new AudioStreamPlayer { Stream = stream, PitchScale = Math.Max(0.01f, pitch) };
        var voice = new Voice(player, gain, loop, music);
        voice.ApplyVolume();
        player.Finished += voice.Finish;
        player.TreeExiting += () => Active.Remove(voice);
        _host.AddChild(player);
        Active.Add(voice);
        player.Play();
        return voice;
    }

    internal sealed class Voice(AudioStreamPlayer player, float gain, bool loop, bool music)
    {
        private float _gain = gain;
        private bool _fading;
        internal bool CombatLoop => loop && !music;
        internal bool Alive => Active.Contains(this) && !_fading;
        internal double Length => player.Stream.GetLength();

        internal void SetPitch(float pitch)
        {
            if (Alive)
                player.PitchScale = Math.Max(0.01f, pitch);
        }

        internal void SetGain(float value)
        {
            if (!Active.Contains(this))
                return;
            _gain = value;
            ApplyVolume();
        }

        internal void ApplyVolume() =>
            player.VolumeLinear = Math.Clamp(_gain * (music ? MusicVolume : SfxVolume), 0f, 1f);

        internal void Stop(bool fade = false)
        {
            if (!Active.Contains(this))
                return;
            if (!fade || _gain <= 0)
            {
                Finish();
                return;
            }
            if (_fading)
                return;

            _fading = true;
            var tween = player.CreateTween().SetIgnoreTimeScale();
            tween.TweenMethod(Callable.From<float>(SetGain), _gain, 0f, 0.06);
            tween.TweenCallback(Callable.From(Finish));
        }

        internal void Finish()
        {
            if (!Active.Remove(this))
                return;
            player.Stop();
            player.QueueFree();
        }
    }
}
