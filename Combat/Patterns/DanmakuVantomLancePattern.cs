using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=59</c> 墨水长枪。
/// <c>d=0</c> 横切后刺三次，单枪带追踪墨点，仅首刺画警示线。
/// <c>d=1</c> 圆形安全区。<c>d=2</c> 从左到右轮询对向双触手。
/// </summary>
internal static class DanmakuVantomLancePattern
{
    internal const int PatternId = 59;

    private const float StartInvulnSeconds = 0.8f;

    private const float SmashRampSeconds = 0.32f;

    private const float AfterCutSeconds = 0.32f;

    private const float StabGapSeconds = 0.24f;

    private const float SmashFadeSeconds = DanmakuSmashCutHost.FadeSmoothSeconds + 0.08f;

    private const int StabCount = 3;

    private const int DualColumnCount = 4;

    private const int SoloDotsPerLance = 4;
    private const int DualDotsPerLance = 2;

    private const float TrailChaseSeconds = 2.6f;

    private const float FirstZoneDelaySeconds = 0.7f;
    private const float ZoneAfterCutSeconds = 1.2f;
    private const float ZoneGapSeconds = 0.5f;
    private const int PreCutWaveCount = 2;
    private const int PostCutWaveCount = 3;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, dualLances: false);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunSafeZonesAsync(enemy, damagePerBullet);

    internal static Task RunDifficulty2Async(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, dualLances: true);

    private static async Task RunSafeZonesAsync(MonsterModel enemy, int damage)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var split = arena.SplitSouls;
        Rect2[] bounds = split == null ? [arena.BulletCoordinateBounds] : [split.LeftBounds, split.RightBounds];
        var random = DanmakuPatternRandom.Create("vantom.lance.safe_zones");
        var beforeCutChase = PickChase(0, PreCutWaveCount);
        var afterCutChase = PickChase(PreCutWaveCount, PostCutWaveCount);
        var angles = bounds.Select(_ => random.NextSingle() * Mathf.Tau).ToArray();
        var waves = new DanmakuVantomLanceZone[bounds.Length];
        var smash = new DanmakuSmashCutHost(arena);
        field.ConfigureBounds(bounds[0].Merge(bounds[^1]));
        field.BeginSimulation(enemy, arena.LocalSoul);
        try
        {
            if (!await WaitTicking(FirstZoneDelaySeconds, field, enemy, smash)
                || !await RunWaves(0, PreCutWaveCount, beforeCutChase))
                return;

            _ = CreatureCmd.TriggerAnim(enemy.Creature, "ATTACK_DOUBLE", 0.4f);
            if (!await WaitTicking(SmashRampSeconds, field, enemy, smash))
                return;

            smash.Cut();
            PlayCutImpact();
            if (!await WaitTicking(ZoneAfterCutSeconds, field, enemy, smash)
                || !await RunWaves(PreCutWaveCount, PostCutWaveCount, afterCutChase))
                return;

            smash.FadeOut();
            await WaitTicking(SmashFadeSeconds, field, enemy, smash);
        }
        finally
        {
            smash.Dispose();
            if (split?.DeathPlayback is { } playback)
                await playback;
            if (IsFieldActive(field))
                field.EndSimulation();
        }

        (int Wave, int Side) PickChase(int first, int count) => split == null
            ? (-1, -1)
            : (first + random.Next(count), random.Next(bounds.Length));

        async Task<bool> RunWaves(int first, int count, (int Wave, int Side) chase)
        {
            for (var wave = first; wave < first + count; wave++)
            {
                if (wave > first && !await WaitTicking(ZoneGapSeconds, field, enemy, smash))
                    return false;
                if (!await RunWave(wave, wave == chase.Wave ? chase.Side : -1))
                    return false;
            }
            return true;
        }

        async Task<bool> RunWave(int wave, int chaseSide)
        {
            try
            {
                for (var i = 0; i < bounds.Length; i++)
                {
                    if (wave > 0)
                        angles[i] += Mathf.Lerp(Mathf.Pi * 0.5f, Mathf.Pi * 1.5f, random.NextSingle());

                    var motion = wave > PreCutWaveCount
                        ? DanmakuVantomLanceZone.Motion.Drifting : DanmakuVantomLanceZone.Motion.Fixed;
                    DanmakuSoul? target = null;
                    if (i == chaseSide)
                    {
                        motion = DanmakuVantomLanceZone.Motion.Tracking;
                        // 每个玩家端瞄自己的对应半魂，伤害仍统一覆盖整个被选中的框。
                        var soul = arena.LocalSoul ?? arena.Souls.FirstOrDefault(s => s.ParticipatesInDanmaku);
                        target = i == 0 ? soul : soul?.RightHalf;
                    }
                    var zone = new DanmakuVantomLanceZone(bounds[i], angles[i], random, motion, target);
                    waves[i] = zone;
                    field.SpawnAt(zone.CreateBullet(damage), enemy, "vantom.lance.safe_zones", (uint)(wave * bounds.Length + i));
                }

                DanmakuCombatSounds.PlayAlert();
                var elapsed = 0f;
                return await WaitTicking(DanmakuVantomLanceZone.TotalSeconds, field, enemy, smash, delta =>
                {
                    var previous = elapsed;
                    elapsed += delta;
                    foreach (var zone in waves)
                        zone.SetElapsed(elapsed);

                    if (previous < DanmakuVantomLanceZone.WarningSeconds && elapsed >= DanmakuVantomLanceZone.WarningSeconds)
                        SfxCmd.Play("event:/sfx/enemy/enemy_attacks/vantom/vantom_inky_lance");
                    else if (previous < DanmakuVantomLanceZone.ContactSeconds && elapsed >= DanmakuVantomLanceZone.ContactSeconds)
                        PlayStabImpact();
                });
            }
            finally
            {
                if (IsFieldActive(field))
                    field.RemoveBulletsWhere(bullet => bullet.VantomLanceZone is { } zone && Array.IndexOf(waves, zone) >= 0);
            }
        }
    }

    private static async Task RunCoreAsync(
        MonsterModel enemy,
        int damagePerBullet,
        bool dualLances)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        field.ConfigureBounds(bounds);
        field.BeginSimulation(enemy, arena.LocalSoul);
        DanmakuInvulnerability.GrantSouls(arena.Souls, StartInvulnSeconds);

        var split = arena.SplitSouls;
        var lanes = split == null
            ? new[] { new LanceLane(bounds, arena.LocalSoul, Transform2D.Identity) }
            : new[]
            {
                new LanceLane(split.LeftBounds, arena.LocalSoul, Transform2D.Identity),
                new LanceLane(split.RightBounds, arena.LocalSoul?.RightHalf, DanmakuSplitSoulSession.TurnAcross(split.RightBounds)),
            };
        var dotsPerLance = dualLances ? DualDotsPerLance : SoloDotsPerLance;
        DanmakuSmashCutHost? smash = null;
        try
        {
            smash = new DanmakuSmashCutHost(arena);
            if (!enemy.Creature.IsDead)
            {
                SfxCmd.Play("event:/sfx/enemy/enemy_attacks/vantom/vantom_inky_lance");
                _ = CreatureCmd.TriggerAnim(enemy.Creature, "ATTACK_DOUBLE", 0.4f);
            }

            await WaitTicking(SmashRampSeconds, field, enemy, smash);
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            smash.Cut();
            PlayCutImpact();
            await WaitTicking(AfterCutSeconds, field, enemy, smash);
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            for (var i = 0; i < StabCount; i++)
            {
                if (!IsFieldActive(field) || enemy.Creature.IsDead)
                    return;

                SfxCmd.Play("event:/sfx/enemy/enemy_attacks/vantom/vantom_inky_lance");

                var stabs = new List<(LanceLane Lane, float X, bool FromTop)>(lanes.Length * 2);
                foreach (var lane in lanes)
                {
                    var (lockedX, fromTop) = SnapshotAim(lane);
                    if (dualLances)
                    {
                        var (leftX, rightX) = DualWaveXs(lane.Bounds, i);
                        stabs.Add((lane, leftX, fromTop));
                        stabs.Add((lane, rightX, !fromTop));
                    }
                    else
                    {
                        stabs.Add((lane, lockedX, fromTop));
                    }
                }

                var showWarning = dualLances || i == 0;
                for (var j = 0; j < stabs.Count; j++)
                {
                    var (lane, x, fromTop) = stabs[j];
                    field.SpawnAt(DanmakuVantomLanceBullet.Create(lane.Bounds, x, fromTop, damagePerBullet, lane.Placement, showWarning),
                        enemy, "vantom.lance.stab", (uint)(i * stabs.Count + j));
                }

                await WaitTicking(DanmakuVantomLanceBullet.TelegraphSeconds, field, enemy, smash);
                if (!IsFieldActive(field) || enemy.Creature.IsDead)
                    return;

                await WaitTicking(DanmakuVantomLanceBullet.ExtendSeconds, field, enemy, smash);
                if (!IsFieldActive(field) || enemy.Creature.IsDead)
                    return;

                PlayStabImpact();
                foreach (var (lane, x, fromTop) in stabs)
                    SpawnTrailInk(field, enemy, lane, x, fromTop, dotsPerLance, damagePerBullet);

                await WaitTicking(
                    DanmakuVantomLanceBullet.HoldSeconds + DanmakuVantomLanceBullet.RetractSeconds,
                    field,
                    enemy,
                    smash);
                if (!IsFieldActive(field) || enemy.Creature.IsDead)
                    return;

                if (i < StabCount - 1)
                    await WaitTicking(StabGapSeconds, field, enemy, smash);
            }

            await WaitUntilTrailGone(TrailChaseSeconds, field, enemy, smash);

            smash.FadeOut();
            await WaitTicking(SmashFadeSeconds, field, enemy, smash);
        }
        finally
        {
            smash?.Dispose();
            if (split?.DeathPlayback is { } playback)
                await playback;
            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    private static void SpawnTrailInk(
        DanmakuBulletField field,
        MonsterModel enemy,
        LanceLane lane,
        float lockedX,
        bool fromTop,
        int dotCount,
        int damage)
    {
        var points = DanmakuVantomInkDotBullet.LanceTrailSlots(lane.Bounds, lockedX, dotCount);
        var extendDirection = fromTop ? lane.Placement.Y : -lane.Placement.Y;
        for (var i = 0; i < points.Count; i++)
        {
            var splashIndex = fromTop ? i : points.Count - 1 - i;
            field.Spawn(
                DanmakuVantomInkDotBullet.CreateLanceTrail(
                    lane.Placement * points[i],
                    i,
                    damage,
                    fromTop,
                    splashIndex,
                    lane.Soul,
                    extendDirection),
                enemy, "vantom.lance.trail");
        }
    }

    /// <summary>
    /// 4 列从左到右：第 0 波 0+1，第 1 波 1+2，第 2 波 2+3。
    /// </summary>
    private static (float LeftX, float RightX) DualWaveXs(Rect2 bounds, int waveIndex)
    {
        var left = Mathf.Clamp(waveIndex, 0, DualColumnCount - 2);
        return (ColumnX(bounds, left), ColumnX(bounds, left + 1));
    }

    private static float ColumnX(Rect2 bounds, int index)
    {
        var t = (index + 0.5f) / DualColumnCount;
        return bounds.Position.X + bounds.Size.X * t;
    }

    private static (float LockedX, bool FromTop) SnapshotAim(LanceLane lane)
    {
        var center = lane.Bounds.GetCenter();
        var soulCenter = lane.Soul is { } soul && GodotObject.IsInstanceValid(soul.Node)
            ? lane.Placement.AffineInverse() * soul.GetHitbox().GetCenter()
            : center;
        var inLowerHalf = soulCenter.Y >= center.Y;
        return (soulCenter.X, inLowerHalf);
    }

    private readonly record struct LanceLane(Rect2 Bounds, DanmakuSoul? Soul, Transform2D Placement);

    private static void PlayCutImpact()
    {
        NGame.Instance?.ScreenShake(ShakeStrength.Strong, ShakeDuration.Short, 90f);
    }

    private static void PlayStabImpact()
    {
        DanmakuCombatSounds.PlayColonImpact(volumeMultiplier: 1.15f);
        NGame.Instance?.ScreenShake(ShakeStrength.Medium, ShakeDuration.Short, 90f);
    }

    private static async Task WaitUntilTrailGone(
        float timeoutSeconds,
        DanmakuBulletField field,
        MonsterModel enemy,
        DanmakuSmashCutHost smash)
    {
        var elapsed = 0f;
        while (elapsed < timeoutSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            if (!field.AnyUnconsumed(DanmakuVantomInkDotBullet.IsLanceTrail))
                return;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            smash.Tick(dt);
            elapsed += dt;
        }
    }

    private static async Task<bool> WaitTicking(
        float seconds,
        DanmakuBulletField field,
        MonsterModel enemy,
        DanmakuSmashCutHost smash,
        Action<float>? tick = null)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return false;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return false;

            smash.Tick(dt);
            tick?.Invoke(dt);
            elapsed += dt;
        }
        return true;
    }

    private static bool IsFieldActive(DanmakuBulletField field)
    {
        if (DanmakuArenaHost.Arena?.BulletField != field)
            return false;

        var node = field.Node;
        return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
    }
}
