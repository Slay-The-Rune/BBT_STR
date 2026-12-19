using System.IO;
using Godot;
using MegaCrit.Sts2.Core.Saves;
using STS2RitsuLib.Audio;

namespace BBT_STR.Combat;

/// <summary>
/// 弹幕战松散音效（mods/BBT_STR/audios/sounds/*.wav）。
/// </summary>
internal static class DanmakuCombatSounds
{
    private const string HurtFileName = "hurt.wav";

    private const string GrazeFileName = "graze.wav";

    private const string SoulBreakFileName = "soulbreak.wav";

    private const string SoulApartFileName = "soulapart.wav";

    private const string ProphecyCrackleFileName = "snd_glassbreak.wav";
    private const string ProphecyRingFileName = "ch4_first_intro_breaking.ogg";

    private const string AlertFileName = "alert.wav";

    /// <summary>对齐 DR <c>snd_heartshot_dr_b</c>：小刀生成预警。</summary>
    private const string KnifeSpawnFileName = "shot_and_soul.wav";

    /// <summary>对齐 DR <c>snd_paper_rise</c>：一圈 / 一波刀阵布置完毕。</summary>
    private const string KnifeWaveCompleteFileName = "paper_rise.wav";

    private const string ColonImpactFileName = "heavier_impact.wav";

    private const string PhrogLandImpactFileName = "impact.wav";

    private const string SlimeSplatFileName = "snd_splash.wav";

    private const string ColonFallFileName = "fall.wav";

    private const string ColonFragmentDropFileName = "stardrop.wav";

    private const string ColonBoostFileName = "boost.wav";

    private const string ColonAriseFileName = "arise.wav";

    private const string ScratchFileName = "scratch.wav";

    private const string KnightRotatingLineFileName = "knight_rotating_line.wav";

    private const string KnightCutFileName = "knight_cut.wav";

    private const string WideSlashLowFileName = "snd_wideslash_low.wav";

    private const string KnightBoxBreakFileName = "snd_knight_boxbreak.wav";

    private const string ChargeShotFireFileName = "snd_chargeshot_fire.wav";

    /// <summary>弩箭钉进战斗框。文件名里的逗号是素材原名，路径按普通文件名传。</summary>
    private const string BoltStickFileName = "Hit,Metal,Arrow,Chainmail_5.mp3";

    private const string SlashFireworkFileName = "slash_firework.wav";

    private const string SmashBurstFileName = "burst.wav";

    private const string SmashRumbleFileName = "rumble.wav";

    private const string GreatShineFileName = "snd_great_shine.ogg";

    private const string GreenBlockFileName = "bell.wav";

    private const string InkletCueHitFileName = "cue_hit.wav";

    private const string InkletBallCollideFileName = "ball_collide.wav";

    private const string InkletBallPocketFileName = "ball_pocket.wav";

    private const string InkletPoolBreakFileName = "pool_break.wav";

    private const float InkletCueHitVolume = 0.4f;

    private const float InkletBallCollideVolume = 0.34f;

    private const float InkletBallPocketVolume = 0.4f;

    private const float InkletPoolBreakVolume = 0.32f;

    private const float SmashRumbleVolumeMultiplier = 0.5f;

    /// <summary><c>boost.wav</c> 实测时长，用于 colon_0 滞空与蓄力白边同步。</summary>
    internal const float ColonBoostDurationSeconds = 1.32f;

    private const float ColonFallVolumeMultiplier = 2.25f;

    private const float ColonFragmentDropVolumeMultiplier = 2.25f;

    /// <summary>DR 原游戏 pitch = 0.5。</summary>
    private const float KnifeSpawnPitch = 0.5f;

    private static IAudioHandle? _knifeSpawnHandle;

    private static IAudioHandle? _colonFallHandle;

    private static string ModAudiosDir =>
        Path.Combine(Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? "", "audios");

    private static string HurtPath => Path.Combine(ModAudiosDir, "sounds", HurtFileName);

    private static string GrazePath => Path.Combine(ModAudiosDir, "sounds", GrazeFileName);

    private static string SoulBreakPath => Path.Combine(ModAudiosDir, "sounds", SoulBreakFileName);

    private static string SoulApartPath => Path.Combine(ModAudiosDir, "sounds", SoulApartFileName);

    private static string ProphecyCracklePath => Path.Combine(ModAudiosDir, "sounds", ProphecyCrackleFileName);
    private static string ProphecyRingPath => Path.Combine(ModAudiosDir, "sounds", ProphecyRingFileName);
    private static string ProphecyImpactPath => Path.Combine(ModAudiosDir, "sounds", "snd_punchmed.wav");

    private static string GreatShinePath => Path.Combine(ModAudiosDir, "sounds", GreatShineFileName);

    private static string AlertPath => Path.Combine(ModAudiosDir, "sounds", AlertFileName);

    private static string KnifeSpawnPath => Path.Combine(ModAudiosDir, "sounds", KnifeSpawnFileName);

    private static string KnifeWaveCompletePath => Path.Combine(ModAudiosDir, "sounds", KnifeWaveCompleteFileName);

    private static string ColonImpactPath => Path.Combine(ModAudiosDir, "sounds", ColonImpactFileName);

    private static string PhrogLandImpactPath => Path.Combine(ModAudiosDir, "sounds", PhrogLandImpactFileName);

    private static string ColonFallPath => Path.Combine(ModAudiosDir, "sounds", ColonFallFileName);

    private static string ColonFragmentDropPath => Path.Combine(ModAudiosDir, "sounds", ColonFragmentDropFileName);

    private static string ColonBoostPath => Path.Combine(ModAudiosDir, "sounds", ColonBoostFileName);

    private static string ColonArisePath => Path.Combine(ModAudiosDir, "sounds", ColonAriseFileName);

    private static string ScratchPath => Path.Combine(ModAudiosDir, "sounds", ScratchFileName);

    private static string InkletCueHitPath => Path.Combine(ModAudiosDir, "sounds", InkletCueHitFileName);

    private static string InkletBallCollidePath => Path.Combine(ModAudiosDir, "sounds", InkletBallCollideFileName);

    private static string InkletBallPocketPath => Path.Combine(ModAudiosDir, "sounds", InkletBallPocketFileName);

    private static string InkletPoolBreakPath => Path.Combine(ModAudiosDir, "sounds", InkletPoolBreakFileName);

    private static string KnightRotatingLinePath => Path.Combine(ModAudiosDir, "sounds", KnightRotatingLineFileName);

    private static string KnightCutPath => Path.Combine(ModAudiosDir, "sounds", KnightCutFileName);

    private static string WideSlashLowPath => Path.Combine(ModAudiosDir, "sounds", WideSlashLowFileName);

    private static string KnightBoxBreakPath => Path.Combine(ModAudiosDir, "sounds", KnightBoxBreakFileName);

    private static string ChargeShotFirePath => Path.Combine(ModAudiosDir, "sounds", ChargeShotFireFileName);

    private static string BoltStickPath => Path.Combine(ModAudiosDir, "sounds", BoltStickFileName);

    private static string SlashFireworkPath => Path.Combine(ModAudiosDir, "sounds", SlashFireworkFileName);

    private static string SmashBurstPath => Path.Combine(ModAudiosDir, "sounds", SmashBurstFileName);

    private static string SmashRumblePath => Path.Combine(ModAudiosDir, "sounds", SmashRumbleFileName);

    private static string PerfectBlockPath => Path.Combine(ModAudiosDir, "sounds", "snd_bell_bounce_short.wav");

    private static string ShieldTurnPath => Path.Combine(ModAudiosDir, "sounds", "snd_wing.wav");

    private static string GreenBlockPath => Path.Combine(ModAudiosDir, "sounds", GreenBlockFileName);

    private static string KinHighFivePath => Path.Combine(ModAudiosDir, "sounds", "kin_highfive.wav");

    /// <summary>雾菇浓雾回合的方向语音，素材自带左右声像；上下两声为居中。</summary>
    private static readonly string[] FogmogCueFileNames = ["up.wav", "down.wav", "left.wav", "right.wav", "lead_in.wav"];

    private static readonly Dictionary<string, float> WavDurations = new();

    private static IAudioHandle? _knightRotatingLineHandle;

    private static IAudioHandle? _smashRumbleHandle;

    internal static void Register()
    {
        TryPreload(HurtPath, "hurt");
        TryPreload(GrazePath, "graze");
        TryPreload(SoulBreakPath, "soulbreak");
        TryPreload(SoulApartPath, "soulapart");
        TryPreload(ProphecyCracklePath, "prophecy_glass");
        TryPreload(ProphecyRingPath, "prophecy_ring");
        TryPreload(ProphecyImpactPath, "prophecy_impact");
        TryPreload(AlertPath, "alert");
        TryPreload(KnifeSpawnPath, "knife_spawn");
        TryPreload(KnifeWaveCompletePath, "knife_wave_complete");
        TryPreload(ColonImpactPath, "colon_impact");
        TryPreload(PhrogLandImpactPath, "phrog_land_impact");
        TryPreload(ColonFallPath, "colon_fall");
        TryPreload(ColonFragmentDropPath, "colon_fragment_drop");
        TryPreload(ColonBoostPath, "colon_boost");
        TryPreload(ColonArisePath, "colon_arise");
        TryPreload(ScratchPath, "scratch");
        TryPreload(KnightRotatingLinePath, "knight_rotating_line");
        TryPreload(KnightCutPath, "knight_cut");
        TryPreload(WideSlashLowPath, "wideslash_low");
        TryPreload(KnightBoxBreakPath, "knight_boxbreak");
        TryPreload(ChargeShotFirePath, "chargeshot_fire");
        TryPreload(BoltStickPath, "bolt_stick");
        TryPreload(SlashFireworkPath, "slash_firework");
        TryPreload(SmashBurstPath, "smash_burst");
        TryPreload(SmashRumblePath, "smash_rumble");
        TryPreload(GreenBlockPath, "green_block");
        TryPreload(Path.Combine(ModAudiosDir, "sounds", "kin_leftblock.wav"), "kin_left");
        TryPreload(Path.Combine(ModAudiosDir, "sounds", "kin_rightblock.wav"), "kin_right");
        TryPreload(KinHighFivePath, "kin_highfive");
        TryPreload(PerfectBlockPath, "green_perfect_block");
        TryPreload(ShieldTurnPath, "green_shield_turn");
        TryPreload(GreatShinePath, "great_shine");
        foreach (var name in FogmogCueFileNames)
            TryPreload(Path.Combine(ModAudiosDir, "sounds", name), $"fogmog_cue_{name}");
    }

    private static void TryPreload(string path, string label)
    {
        if (!File.Exists(path))
        {
            MainFile.Logger.Warn($"DanmakuCombatSounds: {label} sfx not found at {path}");
            return;
        }

        if (!FmodStudioStreamingFiles.TryPreloadAsSound(path))
            MainFile.Logger.Warn($"DanmakuCombatSounds: failed to preload {path}");
    }

    internal static void PlaySoulHurt() => PlaySound(HurtPath);

    internal static void PlayGraze() => PlaySound(GrazePath);

    internal static void PlayIceShock() => PlaySound(Path.Combine(ModAudiosDir, "sounds", "snd_icespell.ogg"));

    internal static void PlayPetrify() => PlaySound(Path.Combine(ModAudiosDir, "sounds", "snd_petrify.wav"));

    /// <summary>绿魂盾挡住可消弹时播放 <c>bell.wav</c>。</summary>
    internal static void PlayGreenBlock() => PlaySound(GreenBlockPath);

    internal static void PlayKinImpact(bool left, float volume = 1f) =>
        PlaySound(Path.Combine(ModAudiosDir, "sounds", left ? "kin_leftblock.wav" : "kin_rightblock.wav"),
            volumeMultiplier: volume);

    internal static void PlayKinHighFive() => PlaySound(KinHighFivePath, volumeMultiplier: 0.8f);

    internal static void PlayPerfectBlock() => PlaySound(PerfectBlockPath);

    internal static void PlayShieldTurn() => PlaySound(ShieldTurnPath, volumeMultiplier: 0.8f);

    internal static void PlayFogmogHeartbeat() => PlaySound(InkletCueHitPath, pitch: 0.42f, volumeMultiplier: 0.62f);

    /// <summary>独立播放 <c>up/down/left/right/lead_in.wav</c> 之一并返回时长；方向可叠声，时长仅用于组尾收声。</summary>
    internal static float PlayFogmogCue(string fileName)
    {
        var path = Path.Combine(ModAudiosDir, "sounds", fileName);
        PlaySound(path);
        return WavDurationSeconds(path);
    }

    private static float WavDurationSeconds(string path)
    {
        if (WavDurations.TryGetValue(path, out var cached))
            return cached;

        var seconds = 0.8f;
        try
        {
            using var reader = new BinaryReader(File.OpenRead(path));
            reader.BaseStream.Position = 12;
            var byteRate = 0;
            while (reader.BaseStream.Position + 8 <= reader.BaseStream.Length)
            {
                var id = new string(reader.ReadChars(4));
                var size = reader.ReadInt32();
                var next = reader.BaseStream.Position + size + (size & 1);
                if (id == "fmt ")
                {
                    reader.BaseStream.Position += 8;
                    byteRate = reader.ReadInt32();
                }
                else if (id == "data" && byteRate > 0)
                {
                    seconds = (float)size / byteRate;
                    break;
                }
                reader.BaseStream.Position = next;
            }
        }
        catch (Exception error)
        {
            MainFile.Logger.Warn($"DanmakuCombatSounds: cannot read wav length of {path}: {error.Message}");
        }

        WavDurations[path] = seconds;
        return seconds;
    }

    internal static void PlayScratch() => PlaySound(ScratchPath);

    /// <summary>Rotating Slash 瞄准循环音。</summary>
    internal static void PlayKnightRotatingLine()
    {
        StopKnightRotatingLine();

        if (!File.Exists(KnightRotatingLinePath))
            return;

        var handle = FmodStudioStreamingFiles.TryCreateSoundHandle(
            KnightRotatingLinePath,
            new AudioPlaybackOptions
            {
                Volume = GetEffectiveSfxVolume(),
                AutoPlay = false,
                UseVanillaRouting = true,
                UsesLoopParameter = true,
                Scope = AudioLifecycleScope.Manual,
                AllowFadeOutOnStop = true,
                DebugName = "Danmaku/KnightRotatingLine",
            });

        if (handle is { IsValid: true } && handle.TryPlay() == true)
        {
            _knightRotatingLineHandle = handle;
            return;
        }

        PlaySound(KnightRotatingLinePath);
    }

    internal static void StopKnightRotatingLine()
    {
        _knightRotatingLineHandle?.TryStop(allowFadeOut: true);
        _knightRotatingLineHandle = null;
    }

    internal static void PlayKnightCut() => PlaySound(KnightCutPath);

    /// <summary>DR <c>snd_wideslash_low</c>：竖斩出刀。</summary>
    internal static void PlayWideSlashLow(float pitch = 1f) =>
        PlaySound(WideSlashLowPath, pitch: pitch, volumeMultiplier: 0.8f);

    /// <summary>DR <c>snd_knight_boxbreak</c>：框裂开。</summary>
    internal static void PlayKnightBoxBreak() =>
        PlaySound(KnightBoxBreakPath, pitch: 1.1f);

    /// <summary>DR <c>snd_chargeshot_fire</c>：齿弹喷出。</summary>
    internal static void PlayChargeShotFire() => PlaySound(ChargeShotFirePath);

    /// <summary>弩箭钉进战斗框。</summary>
    internal static void PlayBoltStick() => PlaySound(BoltStickPath);

    internal static void PlaySlashFirework() => PlaySound(SlashFireworkPath);

    /// <summary>Smash Cut 切开瞬间，对齐 DR <c>snd_scytheburst</c>。</summary>
    internal static void PlaySmashBurst() => PlaySound(SmashBurstPath);

    /// <summary>横切滑动期间循环，对齐 DR <c>snd_rumble</c>（volume 0.5）。</summary>
    internal static void PlaySmashRumble()
    {
        StopSmashRumble();

        if (!File.Exists(SmashRumblePath))
            return;

        var handle = FmodStudioStreamingFiles.TryCreateSoundHandle(
            SmashRumblePath,
            new AudioPlaybackOptions
            {
                Volume = GetScaledSfxVolume(SmashRumbleVolumeMultiplier),
                AutoPlay = false,
                UseVanillaRouting = true,
                UsesLoopParameter = true,
                Scope = AudioLifecycleScope.Manual,
                AllowFadeOutOnStop = true,
                DebugName = "Danmaku/SmashRumble",
            });

        if (handle is { IsValid: true } && handle.TryPlay() == true)
        {
            _smashRumbleHandle = handle;
            return;
        }

        PlaySound(SmashRumblePath, volumeMultiplier: SmashRumbleVolumeMultiplier);
    }

    internal static void StopSmashRumble()
    {
        _smashRumbleHandle?.TryStop(allowFadeOut: true);
        _smashRumbleHandle = null;
    }

    internal static void PlaySoulBreak() => PlaySound(SoulBreakPath);

    internal static void PlayProphecyShatter()
    {
        // Short impact, low glass crackle, then the two slightly detuned ringing tails.
        PlaySound(ProphecyImpactPath, pitch: 0.95f, volumeMultiplier: 0.56f);
        PlaySound(ProphecyCracklePath, pitch: 0.4f, volumeMultiplier: 0.52f);
        PlaySound(ProphecyRingPath, volumeMultiplier: 0.44f);
        PlaySound(ProphecyRingPath, pitch: 0.94f, volumeMultiplier: 0.44f);
    }

    internal static void PlaySoulApart() => PlaySound(SoulApartPath);

    /// <summary>DR <c>snd_great_shine</c>：灵魂闪耀。</summary>
    internal static void PlayGreatShine(float pitch = 1f) =>
        PlaySound(GreatShinePath, pitch: pitch, volumeMultiplier: 0.85f);

    internal static void PlayAlert() => PlaySound(AlertPath);

    /// <summary>每把 <c>knifefan</c> 预警生成时播放；先 stop 再重播，避免连发叠音。</summary>
    internal static void PlayKnifeSpawn()
    {
        StopKnifeSpawn();

        if (!File.Exists(KnifeSpawnPath))
            return;

        var handle = FmodStudioStreamingFiles.TryCreateSoundHandle(
            KnifeSpawnPath,
            new AudioPlaybackOptions
            {
                Volume = GetEffectiveSfxVolume(),
                Pitch = KnifeSpawnPitch,
                AutoPlay = true,
                Scope = AudioLifecycleScope.Combat,
                DebugName = "Danmaku/KnifeSpawn",
            });

        if (handle == null)
            MainFile.Logger.Warn($"DanmakuCombatSounds: failed to play {KnifeSpawnPath}");
        else
            _knifeSpawnHandle = handle;
    }

    /// <summary>一圈 / 一波刀阵布置完毕；同时 stop 生成预警音。</summary>
    internal static void PlayKnifeWaveComplete()
    {
        StopKnifeSpawn();
        PlaySound(KnifeWaveCompletePath);
    }

    internal static void PlayColonImpact(float volumeMultiplier = 1f) =>
        PlaySound(ColonImpactPath, volumeMultiplier: volumeMultiplier);

    internal static void PlayPhrogLandImpact() => PlaySound(PhrogLandImpactPath);

    /// <summary>黏液弹落地 / 分裂。小弹调高音调、压低音量。</summary>
    internal static void PlaySlimeSplat(float volume, float pitch) =>
        PlaySound(Path.Combine(ModAudiosDir, "sounds", SlimeSplatFileName), pitch, volume);

    /// <summary><c>colon_0</c> 垂直坠落期间播放；落底时 <see cref="StopColonFall"/>。</summary>
    internal static void PlayColonFall()
    {
        StopColonFall();

        if (!File.Exists(ColonFallPath))
            return;

        var handle = FmodStudioStreamingFiles.TryCreateSoundHandle(
            ColonFallPath,
            new AudioPlaybackOptions
            {
                Volume = GetScaledSfxVolume(ColonFallVolumeMultiplier),
                AutoPlay = false,
                UseVanillaRouting = true,
                UsesLoopParameter = true,
                Scope = AudioLifecycleScope.Manual,
                AllowFadeOutOnStop = true,
                DebugName = "Danmaku/ColonFall",
            });

        if (handle is { IsValid: true } && handle.TryPlay() == true)
        {
            _colonFallHandle = handle;
            return;
        }

        if (!FmodStudioStreamingFiles.TryPlaySoundFile(
                ColonFallPath,
                GetScaledSfxVolume(ColonFallVolumeMultiplier),
                1f))
            MainFile.Logger.Warn($"DanmakuCombatSounds: failed to play {ColonFallPath}");
    }

    internal static void StopColonFall()
    {
        _colonFallHandle?.TryStop(allowFadeOut: true);
        _colonFallHandle = null;
    }

    /// <summary><c>colon_0</c> 横冲前白线汇拢。</summary>
    internal static void PlayColonArise() => PlaySound(ColonArisePath);

    /// <summary><c>colon_0</c> 滞空蓄力；时长见 <see cref="ColonBoostDurationSeconds"/>。</summary>
    internal static void PlayColonBoost() => PlaySound(ColonBoostPath);

    /// <summary><c>colon_1</c>～<c>colon_4</c> 抛射时播放一次。</summary>
    internal static void PlayColonFragmentDrop() =>
        PlaySound(ColonFragmentDropPath, volumeMultiplier: ColonFragmentDropVolumeMultiplier);

    internal static void PlayInkletCueHit() =>
        PlaySound(InkletCueHitPath, volumeMultiplier: InkletCueHitVolume);

    internal static void PlayInkletBallCollide() =>
        PlaySound(InkletBallCollidePath, volumeMultiplier: InkletBallCollideVolume);

    internal static void PlayInkletBallPocket() =>
        PlaySound(InkletBallPocketPath, volumeMultiplier: InkletBallPocketVolume);

    internal static void PlayInkletPoolBreak() =>
        PlaySound(InkletPoolBreakPath, volumeMultiplier: InkletPoolBreakVolume);

    private static void StopKnifeSpawn()
    {
        _knifeSpawnHandle?.TryStop(allowFadeOut: false);
        _knifeSpawnHandle = null;
    }

    private static void PlaySound(string path, float pitch = 1f, float volumeMultiplier = 1f)
    {
        if (!File.Exists(path))
            return;

        if (!FmodStudioStreamingFiles.TryPlaySoundFile(path, GetScaledSfxVolume(volumeMultiplier), pitch))
            MainFile.Logger.Warn($"DanmakuCombatSounds: failed to play {path}");
    }

    private static float GetScaledSfxVolume(float multiplier) =>
        Mathf.Clamp(GetEffectiveSfxVolume() * multiplier, 0f, 1f);

    internal static float GetEffectiveSfxVolume()
    {
        var settings = SaveManager.Instance.SettingsSave;
        var sfxBus = FmodStudioBusAccess.TryGetVolume(FmodStudioRouting.SfxBus);
        var masterBus = FmodStudioBusAccess.TryGetVolume(FmodStudioRouting.MasterBus);
        if (sfxBus < 0f)
            sfxBus = Mathf.Pow(settings.VolumeSfx, 2f);
        if (masterBus < 0f)
            masterBus = Mathf.Pow(settings.VolumeMaster, 2f);
        return sfxBus * masterBus;
    }
}
