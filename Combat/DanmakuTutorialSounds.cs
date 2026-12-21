using System.IO;
using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// Spamton NEO 教程音。黄魂过场按原脚本的时机播，紫魂过场用同一组里对得上的几下。
/// </summary>
internal static class DanmakuTutorialSounds
{
    private const string NoiseFileName = "snd_noise.wav";

    private const string SpearRiseFileName = "snd_spearrise.wav";

    private const string ClosetImpactFileName = "snd_closet_impact.ogg";

    private const string SwingFileName = "snd_swing.wav";

    private const string ImpactFileName = "snd_impact.wav";

    private const string BellFileName = "snd_bell.wav";

    private const string BombFileName = "snd_bomb.wav";

    private static string SoundsDir =>
        Path.Combine(Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? "", "audios", "sounds");

    private static string NoisePath => Path.Combine(SoundsDir, NoiseFileName);

    private static string SpearRisePath => Path.Combine(SoundsDir, SpearRiseFileName);

    private static string ClosetImpactPath => Path.Combine(SoundsDir, ClosetImpactFileName);

    private static string SwingPath => Path.Combine(SoundsDir, SwingFileName);

    private static string ImpactPath => Path.Combine(SoundsDir, ImpactFileName);

    private static string BellPath => Path.Combine(SoundsDir, BellFileName);

    private static string BombPath => Path.Combine(SoundsDir, BombFileName);

    internal static void Register()
    {
        StrAudio.Preload(NoisePath);
        StrAudio.Preload(SpearRisePath);
        StrAudio.Preload(ClosetImpactPath);
        StrAudio.Preload(SwingPath);
        StrAudio.Preload(ImpactPath);
        StrAudio.Preload(BellPath);
        StrAudio.Preload(BombPath);
    }

    /// <summary>全屏变黑。</summary>
    internal static void PlayNoise() => Play(NoisePath, 1f, 1f);

    /// <summary>一次转向。时停里用一次性播放，避免句柄被时间缩放停住。</summary>
    internal static void PlaySpearRise(float pitch = 0.9f) =>
        Play(SpearRisePath, 1f, Mathf.Clamp(pitch, 0.1f, 2f));

    internal static void StopSpearRise()
    {
    }

    /// <summary>变色冲击，pitch 1.5。</summary>
    internal static void PlayClosetImpact() => Play(ClosetImpactPath, 1f, 1.5f);

    /// <summary>丝线 / 魂心扑过去，pitch 0.5。</summary>
    internal static void PlaySwing() => Play(SwingPath, 1f, 0.5f);

    /// <summary>抓住，或可以开枪了。</summary>
    internal static void PlayImpact() => Play(ImpactPath, 1f, 1f);

    /// <summary>小弹被弹开。音量 0.8，音高 0.7–0.8。</summary>
    internal static void PlayBell() => Play(BellPath, 0.8f, 0.7f + GD.Randf() * 0.1f);

    /// <summary>劈开一节。音量 0.7，音高 1.1–1.3。</summary>
    internal static void PlayBomb() => Play(BombPath, 0.7f, 1.1f + GD.Randf() * 0.2f);

    private static void Play(string path, float volumeMultiplier, float pitch) =>
        StrAudio.Play(path, volumeMultiplier, pitch);
}
