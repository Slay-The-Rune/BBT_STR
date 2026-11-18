using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=1 difficulty=0</c>：刀扇「绽放」。节奏对齐 DR KnifePetal（30fps 帧数 → 秒），
/// 空间尺寸按可玩区比例缩放，不照搬 DR 绝对像素。
/// </summary>
internal static class DanmakuKnifeFanBloomPattern
{
    private const float DrFps = 30f;

    private const float FrameSeconds = 1f / DrFps;

    internal const float DurationSeconds = 240f * FrameSeconds;

    private const int KnivesPerRing = 12;

    /// <summary>圈内逐把生成间隔（DR 为 1 帧；略放慢拼环可读性）。</summary>
    private const float KnifeSpawnIntervalSeconds = 2f * FrameSeconds;

    /// <summary>圆环拼满后、统一发散前的停顿（DR 末刀后 9 帧）。</summary>
    private const float RingLaunchPauseAfterFormSeconds = 9f * FrameSeconds;

    private const float InitialRingCooldownSeconds = 26f * FrameSeconds;

    private const float MinRingCooldownSeconds = 20f * FrameSeconds;

    private const float RingCooldownStepSeconds = 2f * FrameSeconds;

    // 预警略大于激活；圆环视觉尺寸主要靠 RadialOffset + 此处控制。
    private const float WarningScaleX = 1f;

    private const float WarningScaleY = 1f;

    private const float ActiveScaleX = 0.9f;

    private const float ActiveScaleY = 0.9f;

    private readonly record struct ArenaScale(
        float AnchorRadiusMin,
        float AnchorRadiusMax,
        float RadialOffset,
        float MoveSpeed,
        float FadeMarginPx,
        float OffScreenMarginPx);

    private readonly record struct RingParams(
        Vector2 Anchor,
        float BaseDir,
        float FlipSign);

    internal static async Task RunAsync(MonsterModel enemy, int damagePerBullet)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        var rng = enemy.Rng;
        var scale = ComputeArenaScale(bounds);

        field.ConfigureBounds(bounds);
        field.BeginSimulation(enemy, arena.LocalSoul);

        try
        {
            var elapsed = 0f;
            var nextRingAt = 0f;
            var ringCooldown = InitialRingCooldownSeconds;
            var ringIndex = 0u;

            while (elapsed < DurationSeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();

                if (!IsBulletFieldActive(field))
                    return;

                if (elapsed >= nextRingAt)
                {
                    var ring = SampleRing(bounds, rng, scale);
                    _ = SpawnRingAsync(field, ring, scale, damagePerBullet, enemy, ringIndex++);
                    nextRingAt += ringCooldown;
                    ringCooldown = Mathf.Max(
                        MinRingCooldownSeconds,
                        ringCooldown - RingCooldownStepSeconds);
                }

                elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
            }

            while (field.HasActiveBullets)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();

                if (!IsBulletFieldActive(field))
                    return;

                _ = await DanmakuFrameWait.NextClampedDeltaAsync();
            }
        }
        finally
        {
            if (IsBulletFieldActive(field))
                field.EndSimulation();
        }
    }

    private static RingParams SampleRing(Rect2 bounds, Rng rng, ArenaScale scale)
    {
        var center = bounds.GetCenter();
        var anchorRadius = Mathf.Lerp(
            scale.AnchorRadiusMin,
            scale.AnchorRadiusMax,
            rng.NextFloat());
        var anchorAngle = rng.NextFloat() * Mathf.Tau;
        var anchor = center + Vector2.FromAngle(anchorAngle) * anchorRadius;
        var baseDir = rng.NextFloat() * Mathf.Tau;
        var flip = rng.NextBool() ? 1f : -1f;
        return new RingParams(anchor, baseDir, flip);
    }

    private static async Task SpawnRingAsync(
        DanmakuBulletField field,
        RingParams ring,
        ArenaScale scale,
        int damagePerBullet,
        MonsterModel enemy,
        uint ringIndex)
    {
        var ringKnives = new List<DanmakuBullet>(KnivesPerRing);

        for (var slot = KnivesPerRing; slot >= 1; slot--)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();

            if (!IsBulletFieldActive(field))
                return;

            var petalDir = ring.BaseDir + Mathf.Tau / KnivesPerRing * slot;
            var knifeAnchor = ring.Anchor + Vector2.FromAngle(petalDir) * scale.RadialOffset;

            if (field.SpawnAt(DanmakuKnifeFanBullet.CreateBloom(
                    knifeAnchor,
                    petalDir,
                    ring.FlipSign,
                    damagePerBullet,
                    scale.FadeMarginPx,
                    scale.OffScreenMarginPx,
                    scale.MoveSpeed,
                    WarningScaleX,
                    WarningScaleY,
                    ActiveScaleX,
                    ActiveScaleY), enemy, "knife.bloom.ring", (ringIndex << 8) | (uint)slot) is { } knife)
            {
                ringKnives.Add(knife);
                DanmakuCombatSounds.PlayKnifeSpawn();
            }

            await DanmakuFrameWait.WaitSecondsAsync(KnifeSpawnIntervalSeconds);
        }

        await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();

        if (!IsBulletFieldActive(field))
            return;

        DanmakuCombatSounds.PlayKnifeWaveComplete();
        await DanmakuFrameWait.WaitSecondsAsync(RingLaunchPauseAfterFormSeconds);

        foreach (var knife in ringKnives)
            DanmakuKnifeFanBullet.ActivateBloom(knife);
    }

    private static ArenaScale ComputeArenaScale(Rect2 bounds)
    {
        var arenaSize = Mathf.Min(bounds.Size.X, bounds.Size.Y);
        var half = arenaSize * 0.5f;

        // 锚点：框心外侧（72–90% 半宽）；圆环步长见 RadialOffset。
        return new ArenaScale(
            AnchorRadiusMin: half * 0.90f,
            AnchorRadiusMax: half * 0.90f,
            RadialOffset: arenaSize * 0.024f,
            MoveSpeed: arenaSize * (220f / 336f),
            FadeMarginPx: arenaSize * 0.15f,
            OffScreenMarginPx: arenaSize * 0.24f);
    }

    private static bool IsBulletFieldActive(DanmakuBulletField field) =>
        DanmakuArenaHost.Arena?.BulletField == field
        && GodotObject.IsInstanceValid(field.Node);
}
