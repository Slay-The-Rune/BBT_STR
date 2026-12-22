using System.IO;
using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// 橙魂音效。只播放用户放进约定目录的原作文件，缺文件时跳过并打一行日志。
/// 目录：<c>res://BBT_STR/audios/sounds/&lt;原名&gt;.wav</c> 或 <c>.ogg</c>。
/// 编译后同样会拷到模组目录 <c>audios/sounds/</c>，运行时两处都会找。
/// </summary>
internal static class DanmakuOrangeSoulSounds
{
    private static StrAudio.Voice? _loop;
    private sealed class ChargeChannel
    {
        internal ChargeSound? Voice;
    }

    private static ref ChargeSound? _charge => ref SoulSimulation.State<ChargeChannel>().Voice;

    private static string SoundPath(string name)
    {
        var dir = Path.Combine(Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? "", "audios", "sounds");
        var wav = Path.Combine(dir, name + ".wav");
        if (StrAudio.Available(wav))
            return wav;
        return Path.Combine(dir, name + ".ogg");
    }

    internal static void BeginChargeLoop()
    {
        // 按下那一帧先把音高设成 0.25、音量 0.5。同一逻辑帧里按住分支会立刻改成爬升公式。
        StopChargeLoop();
        _charge = new ChargeSound(SoundPath("snd_chargeshot_charge"), 0.5f, 0.25f);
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
        _loop?.SetGain(volume);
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
        _loop = StrAudio.Play(SoundPath(name), scriptVolume, pitch, loop: true);
    }

    private static void StopLoop()
    {
        _loop?.Stop();
        _loop = null;
    }

    private static void Play(string name, float scriptVolume, float pitch) =>
        StrAudio.Play(SoundPath(name), scriptVolume, pitch);
}
