using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Random;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=52</c>：旧日雕像旋转斩击 — 对齐 Deltarune Rotating Slash 视觉
///（预警线持续原地旋转 / 框内高光 / 超长三角刀光 / bm_add 圆+魂白环 / 强抖框 / 粒子），
/// 瞄准约 1s 后立刻释放；波次线条数随 <c>d</c> 升级；<c>d=2</c> 末波为大风车连斩。
/// </summary>
internal static class DanmakuBygoneEffigySlashPattern
{
    private static readonly int[] WaveLineCountsDifficulty0 = [1, 2, 2, 3];

    private static readonly int[] WaveLineCountsDifficulty1 = [2, 3, 3, 4];

    /// <summary>d=2 前三段；第四段为风车终段。</summary>
    private static readonly int[] WaveLineCountsDifficulty2PreWindmill = [3, 3, 4];

    private const float FrameSeconds = 1f / 60f;

    private const float StagesPerSecond = 30f;

    /// <summary>DR 式瞄准：角速度从 16°/帧 减速到 2°/帧，约 1s 后直接释放（无硬停顿）。</summary>
    private const float AimSeconds = 1.0f;

    private const float CooldownSeconds = 0.2f;

    private const float GapBetweenWavesSeconds = 0.15f;

    private const float RotationStartDegPerFrame = 16f;

    private const float RotationGoalDegPerFrame = 2f;

    private const float RotationChangeDegPerFrame = 1f;

    /// <summary>风车两线夹角（度）闭区间 [min, max]。</summary>
    private const float WindmillLineSeparationMinDeg = 15f;

    private const float WindmillLineSeparationMaxDeg = 75f;

    /// <summary>风车预警比普通波次多停留的时间（秒）；旋转同步加长。</summary>
    private const float WindmillAimExtraSeconds = 0.3f;

    /// <summary>风车连斩次数（多于 DR 28，配合更小转角）。</summary>
    private const int WindmillSlashCount = 40;

    /// <summary>每斩后的转角起步 / 上限（小于 DR 16→24，避免一次跳太大）。</summary>
    private const float WindmillSpeedGainStart = 8f;

    private const float WindmillSpeedGainMax = 14f;

    private const float WindmillSpeedGainStep = 0.5f;

    /// <summary>连斩间隔（秒）。</summary>
    private const float WindmillSlashIntervalSeconds = 0.08f;

    private const float WindmillSettleSeconds = 0.35f;

    private const float WindmillCooldownSeconds = 0.12f;

    // 原版 BygoneEffigy.SlashMove 从启动 Attack 到命中的时间。
    private const float SlashLeadSeconds = 0.1f;

    private static readonly ConditionalWeakTable<MonsterModel, WaveCounter> WaveCounters = new();

    private sealed class WaveCounter
    {
        internal int Index;
    }

    internal static Task RunAsync(MonsterModel enemy, int damagePerBullet) =>
        RunDifficulty0Async(enemy, damagePerBullet);

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, WaveLineCountsDifficulty0, dualOppositeAim: false, windmillFinale: false);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, WaveLineCountsDifficulty1, dualOppositeAim: true, windmillFinale: false);

    internal static Task RunDifficulty2Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(
            enemy,
            damagePerBullet,
            WaveLineCountsDifficulty2PreWindmill,
            dualOppositeAim: true,
            windmillFinale: true);

    private static async Task RunAsync(
        MonsterModel enemy,
        int damagePerBullet,
        int[] waveLineCounts,
        bool dualOppositeAim,
        bool windmillFinale)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        var rng = enemy.Rng;
        var fx = DanmakuRotatingSlashFxHost.Attach(arena);

        field.ConfigureBounds(bounds);
        field.BeginSimulation(enemy, arena.LocalSoul);

        try
        {
            for (var wave = 0; wave < waveLineCounts.Length; wave++)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!IsBulletFieldActive(field))
                    return;

                var lineCount = waveLineCounts[wave];
                _ = NextLineCount(enemy);

                await RunWaveAsync(
                    field,
                    arena,
                    fx,
                    bounds,
                    rng,
                    enemy,
                    damagePerBullet,
                    lineCount,
                    dualOppositeAim,
                    moveIndex: Math.Max(0, DanmakuBygoneEffigySlashSchedule.LastTakenIndex),
                    waveIndex: wave);

                if (wave + 1 < waveLineCounts.Length || windmillFinale)
                    await WaitSeconds(field, GapBetweenWavesSeconds);
            }

            if (windmillFinale)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!IsBulletFieldActive(field))
                    return;

                await RunWindmillFinaleAsync(field, arena, fx, bounds, rng, enemy, damagePerBullet);
            }
        }
        finally
        {
            DanmakuCombatSounds.StopKnightRotatingLine();
            fx.EndShake(arena);
            fx.Dispose();
            if (IsBulletFieldActive(field))
                field.EndSimulation();
        }
    }

    /// <summary>
    /// 用 Seed+斩击序号+波次派生独立 Rng 抽锁魂（不推进 monster.Rng，避免抖框等按帧消耗导致联机分叉）。
    /// 候选按 NetId 排序，保证两端同一索引。
    /// </summary>
    private static DanmakuSoul? PickLockedAimSoul(DanmakuArena arena, MonsterModel enemy, int moveIndex, int waveIndex)
    {
        var candidates = new List<DanmakuSoul>();
        foreach (var soul in arena.Souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node) || !soul.ParticipatesInDanmaku)
                continue;
            candidates.Add(soul);
        }

        if (candidates.Count == 0)
            return arena.LocalSoul;

        candidates.Sort((a, b) => (a.BoundPlayerNetId ?? 0UL).CompareTo(b.BoundPlayerNetId ?? 0UL));
        // 不推进 monster.Rng：抖框等按帧消耗会让 Counter 在联机两端分叉。
        var salt = unchecked((uint)(moveIndex * 32 + waveIndex));
        var idHash = unchecked((uint)MegaCrit.Sts2.Core.Helpers.StringHelper.GetDeterministicHashCode(enemy.Id.Entry));
        var pickRng = new Rng(idHash + salt, "bbt_str_effigy_slash_aim");
        return candidates[pickRng.NextInt(0, candidates.Count)];
    }

    private static int NextLineCount(MonsterModel enemy)
    {
        if (!WaveCounters.TryGetValue(enemy, out var counter))
        {
            counter = new WaveCounter();
            WaveCounters.Add(enemy, counter);
        }

        var index = Math.Clamp(counter.Index, 0, WaveLineCountsDifficulty0.Length - 1);
        var count = WaveLineCountsDifficulty0[index];
        if (counter.Index < WaveLineCountsDifficulty0.Length - 1)
            counter.Index++;
        return count;
    }

    private static async Task RunWaveAsync(
        DanmakuBulletField field,
        DanmakuArena arena,
        DanmakuRotatingSlashFxHost fx,
        Rect2 bounds,
        Rng rng,
        MonsterModel enemy,
        int damagePerBullet,
        int lineCount,
        bool dualOppositeAim,
        int moveIndex,
        int waveIndex)
    {
        var soul = PickLockedAimSoul(arena, enemy, moveIndex, waveIndex);
        var aim = soul != null
            ? soul.GetHitbox().GetCenter()
            : bounds.GetCenter();

        var spin = rng.NextFloat() < 0.5f ? -1f : 1f;
        var aimDirection = rng.NextFloat() * 360f;
        var aimDirectionOpposite = aimDirection;
        var randomOffset = rng.NextFloat() * 360f;
        var rotationSpeed = RotationStartDegPerFrame;

        DanmakuCombatSounds.PlayKnightRotatingLine();
        fx.SpawnCircle(aim);

        var totalAimFrames = AimSeconds * StagesPerSecond;
        var colorR = 128f;
        var colorG = 128f;
        var colorB = 128f;

        var aimElapsed = 0f;
        while (aimElapsed < AimSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsBulletFieldActive(field))
                return;

            var dt = await DanmakuFrameWait.NextDeltaAsync();

            // 将原版闪身前摇放在预警末尾，不延后刀光和判定。
            const float launchAt = AimSeconds - SlashLeadSeconds;
            if (aimElapsed < launchAt && aimElapsed + dt >= launchAt)
                PlayTeleportSlash(enemy, rapid: false);

            var frame = dt * StagesPerSecond;
            aimDirection += rotationSpeed * spin * frame;
            if (dualOppositeAim)
                aimDirectionOpposite += rotationSpeed * -spin * frame;
            rotationSpeed = Mathf.MoveToward(rotationSpeed, RotationGoalDegPerFrame, RotationChangeDegPerFrame * frame);

            ApproachMarkerColor(ref colorR, ref colorG, ref colorB, dt);
            var tint = new Color(colorR / 255f, colorG / 255f, colorB / 255f);
            fx.ShowAimMarkers(
                aim,
                lineCount,
                aimDirection,
                randomOffset,
                Mathf.Max(aimElapsed * StagesPerSecond, 1f),
                totalAimFrames,
                tint,
                dualOppositeAim ? aimDirectionOpposite : null);
            fx.TickCircle(dt);
            fx.TickParticles(dt);
            aimElapsed += dt;
        }

        DanmakuCombatSounds.StopKnightRotatingLine();
        DanmakuCombatSounds.PlayKnightCut();
        DanmakuCombatSounds.PlaySlashFirework();
        fx.HideAimMarkers();

        var angles = BuildSlashAngles(lineCount, aimDirection, randomOffset, rng);
        if (dualOppositeAim)
        {
            angles.AddRange(BuildSlashAngles(lineCount, aimDirectionOpposite, randomOffset, rng));
            ShuffleAngles(angles, rng);
        }

        await FireAngleBurstAsync(field, arena, fx, rng, enemy, damagePerBullet, aim, angles);
        await SettleAndCooldownAsync(field, arena, fx, rng);
    }

    /// <summary>
    /// 大风车终段：框心双线同向旋转（夹角 75°）；预警只在首斩前出现一次，
    /// 之后连续斩击，每斩后按加速角速度再转一截。
    /// </summary>
    private static async Task RunWindmillFinaleAsync(
        DanmakuBulletField field,
        DanmakuArena arena,
        DanmakuRotatingSlashFxHost fx,
        Rect2 bounds,
        Rng rng,
        MonsterModel enemy,
        int damagePerBullet)
    {
        // RS2：aim 锁战斗框中心
        var aim = bounds.GetCenter();
        var spin = rng.NextFloat() < 0.5f ? -1f : 1f;
        var aimDirection = rng.NextFloat() * 360f;
        var lineSeparation = Mathf.Lerp(
            WindmillLineSeparationMinDeg,
            WindmillLineSeparationMaxDeg,
            rng.NextFloat());
        var rotationSpeed = RotationStartDegPerFrame;
        var aimSeconds = AimSeconds + WindmillAimExtraSeconds;

        DanmakuCombatSounds.PlayKnightRotatingLine();
        fx.SpawnCircle(aim);

        var totalAimFrames = aimSeconds * StagesPerSecond;
        var colorR = 128f;
        var colorG = 128f;
        var colorB = 128f;

        // —— 仅一次瞄准预警（双线同向，夹角随机 [15,75]；预警多停 0.3s）——
        var aimElapsed = 0f;
        while (aimElapsed < aimSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsBulletFieldActive(field))
                return;

            var dt = await DanmakuFrameWait.NextDeltaAsync();

            var frame = dt * StagesPerSecond;
            aimDirection += rotationSpeed * spin * frame;
            rotationSpeed = Mathf.MoveToward(rotationSpeed, RotationGoalDegPerFrame, RotationChangeDegPerFrame * frame);

            ApproachMarkerColor(ref colorR, ref colorG, ref colorB, dt);
            var tint = new Color(colorR / 255f, colorG / 255f, colorB / 255f);
            var secondary = aimDirection + lineSeparation;
            fx.ShowAimMarkers(
                aim,
                slashNumber: 1,
                aimDirection,
                randomOffset: 0f,
                Mathf.Max(aimElapsed * StagesPerSecond, 1f),
                totalAimFrames,
                tint,
                secondary);
            fx.TickCircle(dt);
            fx.TickParticles(dt);
            aimElapsed += dt;
        }

        DanmakuCombatSounds.StopKnightRotatingLine();
        fx.HideAimMarkers();
        fx.BeginShake(arena);

        var speedGain = WindmillSpeedGainStart;
        for (var slash = 0; slash < WindmillSlashCount; slash++)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsBulletFieldActive(field))
                return;

            PlayTeleportSlash(enemy, rapid: slash + 1 < WindmillSlashCount);
            DanmakuCombatSounds.PlayKnightCut();
            DanmakuCombatSounds.PlaySlashFirework();

            SpawnSlashBeam(field, fx, rng, enemy, damagePerBullet, aim, aimDirection);
            SpawnSlashBeam(
                field,
                fx,
                rng,
                enemy,
                damagePerBullet,
                aim,
                aimDirection + lineSeparation);

            // DR：每进入一次 slash 状态转一次，再加速
            aimDirection += speedGain * spin;
            speedGain = Mathf.MoveToward(speedGain, WindmillSpeedGainMax, WindmillSpeedGainStep);

            if (slash + 1 >= WindmillSlashCount)
                break;

            var wait = 0f;
            while (wait < WindmillSlashIntervalSeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!IsBulletFieldActive(field))
                    return;

                wait += await TickFxFrame(field, arena, fx, rng);
            }
        }

        await SettleAndCooldownAsync(
            field,
            arena,
            fx,
            rng,
            WindmillSettleSeconds,
            WindmillCooldownSeconds);
    }

    private static async Task FireAngleBurstAsync(
        DanmakuBulletField field,
        DanmakuArena arena,
        DanmakuRotatingSlashFxHost fx,
        Rng rng,
        MonsterModel enemy,
        int damagePerBullet,
        Vector2 aim,
        List<float> angles)
    {
        fx.BeginShake(arena);

        for (var i = 0; i < angles.Count; i++)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsBulletFieldActive(field))
                return;

            SpawnSlashBeam(field, fx, rng, enemy, damagePerBullet, aim, angles[i]);
            await TickFxFrame(field, arena, fx, rng);
        }
    }

    private static void PlayTeleportSlash(MonsterModel enemy, bool rapid)
    {
        if (enemy is not BygoneEffigy || enemy.Creature.IsDead
            || enemy.Creature.GetCreatureNode() is not { HasSpineAnimation: true } actor)
            return;

        // 与原版 SlashMove 一样，用最左侧玩家定位攻击骨骼。闪出、挥镰和归位都由 Attack 播放。
        var target = actor.GetSpecialNode<Node2D>("Visuals/SpineBoneNode");
        var player = enemy.CombatState?.PlayerCreatures
            .Select(creature => creature.GetCreatureNode())
            .Where(node => node != null)
            .MinBy(node => node!.GlobalPosition.X);
        if (target != null && player != null)
        {
            var x = player.GlobalPosition.X + 1500f * actor.Visuals.Scale.X;
            target.GlobalPosition = new Vector2(x, target.GlobalPosition.Y);
        }

        NCombatRoom.Instance?.RadialBlur(VfxPosition.Left);
        actor.SetAnimationTrigger("Attack");
        if (!rapid)
            return;

        // 风车下一刀在 0.08s 后到来。压缩整个瞬移动作，末刀仍按原速收势。
        using var track = actor.SpineAnimation.GetCurrentTrack();
        if (track?.GetAnimationName() != "attack")
            return;

        track.SetMixDuration(0f);
        track.SetTimeScale(track.GetAnimationEnd() / WindmillSlashIntervalSeconds);
    }

    private static void SpawnSlashBeam(
        DanmakuBulletField field,
        DanmakuRotatingSlashFxHost fx,
        Rng rng,
        MonsterModel enemy,
        int damagePerBullet,
        Vector2 aim,
        float directionDegrees)
    {
        var slashDirPositive = rng.NextFloat() < 0.5f;
        var visual = fx.SpawnBeam(aim, directionDegrees, slashDirPositive);
        var bullet = DanmakuRotatingSlashBeamBullet.Create(
            aim,
            directionDegrees,
            slashDirPositive,
            damagePerBullet,
            visual);
        field.Spawn(bullet, enemy, "effigy.slash.beam");
        fx.SpawnSlashParticles(aim, directionDegrees, rng);
    }

    private static async Task SettleAndCooldownAsync(
        DanmakuBulletField field,
        DanmakuArena arena,
        DanmakuRotatingSlashFxHost fx,
        Rng rng,
        float settleSeconds = 0.45f,
        float cooldownSeconds = CooldownSeconds)
    {
        var settle = 0f;
        while (settle < settleSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsBulletFieldActive(field))
                return;

            settle += await TickFxFrame(field, arena, fx, rng);
        }

        fx.EndShake(arena);
        await WaitSeconds(field, cooldownSeconds, dt =>
        {
            fx.TickCircle(dt);
            fx.TickParticles(dt);
        });
    }

    private static List<float> BuildSlashAngles(int lineCount, float aimDirection, float randomOffset, Rng rng)
    {
        var list = new List<float>(lineCount);
        for (var a = 0; a < lineCount; a++)
            list.Add((360f / (lineCount * 2f)) * a + randomOffset + aimDirection);

        ShuffleAngles(list, rng);
        return list;
    }

    private static void ShuffleAngles(List<float> list, Rng rng)
    {
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = rng.NextInt(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    private static void ApproachMarkerColor(ref float r, ref float g, ref float b, float delta)
    {
        var step = (128f / 14f) * (delta * StagesPerSecond);
        r = Mathf.MoveToward(r, 255f, step);
        g = Mathf.MoveToward(g, 0f, step);
        b = Mathf.MoveToward(b, 0f, step);
    }

    private static async Task<float> TickFxFrame(
        DanmakuBulletField field,
        DanmakuArena arena,
        DanmakuRotatingSlashFxHost fx,
        Rng rng)
    {
        var dt = await DanmakuFrameWait.NextDeltaAsync();
        fx.TickBeams(dt, out var shake);
        if (shake)
            fx.TickShake(arena, rng);
        else
            fx.EndShake(arena);

        fx.TickCircle(dt);
        fx.TickParticles(dt);
        _ = field;
        return dt;
    }

    private static async Task WaitSeconds(
        DanmakuBulletField field,
        float seconds,
        Action<float>? perFrame = null)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsBulletFieldActive(field))
                return;

            var dt = await DanmakuFrameWait.NextDeltaAsync();
            perFrame?.Invoke(dt);
            elapsed += dt;
        }
    }

    private static bool IsBulletFieldActive(DanmakuBulletField field)
    {
        if (DanmakuArenaHost.Arena?.BulletField != field)
            return false;

        var node = field.Node;
        return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
    }
}
