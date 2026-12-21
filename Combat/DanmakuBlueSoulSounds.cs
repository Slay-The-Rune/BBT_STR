using System.IO;
using Godot;

namespace BBT_STR.Combat;

/// <summary>蓝魂跳跃 / 冲刺音效（对齐 Celeste 左右与双冲粉/红分支）。</summary>
internal static class DanmakuBlueSoulSounds
{
    private const string JumpFileName = "blue_jump.wav";
    private const string JumpWallLeftFileName = "blue_jump_wall_left.wav";
    private const string JumpWallRightFileName = "blue_jump_wall_right.wav";
    private const string DashPinkLeftFileName = "blue_dash_pink_left.wav";
    private const string DashPinkRightFileName = "blue_dash_pink_right.wav";
    private const string DashRedLeftFileName = "blue_dash_red_left.wav";
    private const string DashRedRightFileName = "blue_dash_red_right.wav";
    private const string SpringFileName = "spring.wav";
    private const string CrumbleFileName = "platform_disintegrate.wav";
    private const string EggGetFileName = "egg_get_1000.wav";
    private const string EggTouchFileName = "egg_touch.wav";
    private const string EggLaughFileName = "egg_laugh.wav";
    private const string EggFlyawayFileName = "egg_flyaway.wav";
    private const string EggWingflap1FileName = "egg_wingflap_01.wav";
    private const string EggWingflap2FileName = "egg_wingflap_02.wav";
    private const string EggWingflap3FileName = "egg_wingflap_03.wav";
    private const string SecretFileName = "secret_revealed.wav";
    private const string BoopFileName = "thing_booped.wav";

    private static string SoundsDir =>
        Path.Combine(Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? "", "audios", "sounds");

    private static string JumpPath => Path.Combine(SoundsDir, JumpFileName);
    private static string JumpWallLeftPath => Path.Combine(SoundsDir, JumpWallLeftFileName);
    private static string JumpWallRightPath => Path.Combine(SoundsDir, JumpWallRightFileName);
    private static string DashPinkLeftPath => Path.Combine(SoundsDir, DashPinkLeftFileName);
    private static string DashPinkRightPath => Path.Combine(SoundsDir, DashPinkRightFileName);
    private static string DashRedLeftPath => Path.Combine(SoundsDir, DashRedLeftFileName);
    private static string DashRedRightPath => Path.Combine(SoundsDir, DashRedRightFileName);
    private static string SpringPath => Path.Combine(SoundsDir, SpringFileName);
    private static string CrumblePath => Path.Combine(SoundsDir, CrumbleFileName);
    private static string EggGetPath => Path.Combine(SoundsDir, EggGetFileName);
    private static string EggTouchPath => Path.Combine(SoundsDir, EggTouchFileName);
    private static string EggLaughPath => Path.Combine(SoundsDir, EggLaughFileName);
    private static string EggFlyawayPath => Path.Combine(SoundsDir, EggFlyawayFileName);
    private static string EggWingflap1Path => Path.Combine(SoundsDir, EggWingflap1FileName);
    private static string EggWingflap2Path => Path.Combine(SoundsDir, EggWingflap2FileName);
    private static string EggWingflap3Path => Path.Combine(SoundsDir, EggWingflap3FileName);

    private static int _wingflapCursor;
    private static string SecretPath => Path.Combine(SoundsDir, SecretFileName);
    private static string BoopPath => Path.Combine(SoundsDir, BoopFileName);

    internal static void Register()
    {
        StrAudio.Preload(JumpPath);
        StrAudio.Preload(JumpWallLeftPath);
        StrAudio.Preload(JumpWallRightPath);
        StrAudio.Preload(DashPinkLeftPath);
        StrAudio.Preload(DashPinkRightPath);
        StrAudio.Preload(DashRedLeftPath);
        StrAudio.Preload(DashRedRightPath);
        StrAudio.Preload(SpringPath);
        StrAudio.Preload(CrumblePath);
        StrAudio.Preload(EggGetPath);
        StrAudio.Preload(EggTouchPath);
        StrAudio.Preload(EggLaughPath);
        StrAudio.Preload(EggFlyawayPath);
        StrAudio.Preload(EggWingflap1Path);
        StrAudio.Preload(EggWingflap2Path);
        StrAudio.Preload(EggWingflap3Path);
        StrAudio.Preload(SecretPath);
        StrAudio.Preload(BoopPath);
    }

    internal static void PlayJump() => PlayOneShot(JumpPath);

    /// <summary>墙跳：dir &gt; 0 向右弹（离左墙），播 left 侧音效命名对齐 Celeste。</summary>
    internal static void PlayWallJump(int dir) =>
        PlayOneShot(dir < 0 ? JumpWallRightPath : JumpWallLeftPath);

    /// <summary>
    /// 对齐 Celeste <c>CallDashEvents</c>：双冲用粉，单冲用红；朝向按冲刺方向选左右。
    /// </summary>
    internal static void PlayDash(Vector2 dashDir, bool wasDashB, int facing)
    {
        var right = dashDir.Y < 0f || (dashDir.Y == 0f && dashDir.X > 0f);
        if (dashDir == Vector2.Zero)
            right = facing >= 0;

        string path;
        if (right)
            path = wasDashB ? DashPinkRightPath : DashRedRightPath;
        else
            path = wasDashB ? DashPinkLeftPath : DashRedLeftPath;

        PlayOneShot(path);
    }

    internal static void PlaySpring() => PlayOneShot(SpringPath);

    internal static void PlayCrumble() => PlayOneShot(CrumblePath);

    internal static void PlayEggGet() => PlayOneShot(EggGetPath);

    internal static void PlayEggTouch() => PlayOneShot(EggTouchPath);

    internal static void PlayEggLaugh() => PlayOneShot(EggLaughPath);

    internal static void PlayEggFlyaway() => PlayOneShot(EggFlyawayPath);

    /// <summary>三声扑腾轮流，对齐蔚蓝 <c>strawberry_wingflap</c> 的多取材。</summary>
    internal static void PlayEggWingflap()
    {
        var path = _wingflapCursor switch
        {
            0 => EggWingflap1Path,
            1 => EggWingflap2Path,
            _ => EggWingflap3Path,
        };
        _wingflapCursor = (_wingflapCursor + 1) % 3;
        PlayOneShot(path);
    }

    internal static void PlaySecret() => PlayOneShot(SecretPath);

    internal static void PlayBoop() => PlayOneShot(BoopPath);

    private static void PlayOneShot(string path) => StrAudio.Play(path);
}
