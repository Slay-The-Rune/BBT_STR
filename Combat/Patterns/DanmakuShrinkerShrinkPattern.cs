using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=10 difficulty=0</c>：缩小甲虫「缩小」— 框底甲虫头双发射弧形光波，碰框反弹，擦身缩小灵魂。
/// </summary>
internal static class DanmakuShrinkerShrinkPattern
{
    private const float SpawnIntervalSeconds = 0.4f;

    private const float WaveSpeedPxPerSec = 150f;

    private const float SpawnPhaseSeconds = 5f;

    /// <summary>发射结束后最多再等这么久（末波存活 2s）。</summary>
    private const float DrainTimeoutSeconds = DanmakuShrinkWaveBullet.LifeSeconds + 0.2f;

    private const float SpawnStartDelaySeconds = 0.2f;

    private const float UpwardSpreadRadians = Mathf.Pi * 0.35f;

    internal static async Task RunAsync(MonsterModel enemy, int damagePerBullet)
    {
        _ = damagePerBullet;

        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        var rng = enemy.Rng;
        var head = DanmakuShrinkHeadProp.Create();
        arena.Interior.AddChildSafely(head.Node);
        head.PlaceBelowArena(bounds);

        field.ConfigureBounds(bounds);
        field.BeginSimulation(enemy, arena.LocalSoul);
        field.RegisterGrazeTarget(head.GrazeTarget);

        try
        {
            var elapsed = 0f;
            var nextSpawnAt = SpawnStartDelaySeconds;
            uint wave = 0;

            while (elapsed < SpawnPhaseSeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();

                if (!IsBulletFieldActive(field))
                    break;

                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();

                if (elapsed >= nextSpawnAt)
                {
                    SpawnWavePair(field, head, enemy, rng, wave++);
                    nextSpawnAt += SpawnIntervalSeconds;
                }

                elapsed += dt;
            }

            var drainElapsed = 0f;
            while (field.HasActiveBullets && drainElapsed < DrainTimeoutSeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();

                if (!IsBulletFieldActive(field))
                    break;

                drainElapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
            }
        }
        finally
        {
            field.UnregisterGrazeTarget(head.GrazeTarget);
            head.Dispose();

            if (IsBulletFieldActive(field))
                field.EndSimulation();
        }
    }

    private static void SpawnWavePair(
        DanmakuBulletField field, DanmakuShrinkHeadProp head, MonsterModel enemy, Rng rng, uint wave)
    {
        SpawnWave(field, head.GetEmitterPosition(DanmakuShrinkHeadProp.LeftEmitterOffset), enemy, rng, wave, leftBias: true);
        SpawnWave(field, head.GetEmitterPosition(DanmakuShrinkHeadProp.RightEmitterOffset), enemy, rng, wave, leftBias: false);
    }

    private static void SpawnWave(
        DanmakuBulletField field,
        Vector2 emitterPosition,
        MonsterModel enemy,
        Rng rng,
        uint wave,
        bool leftBias)
    {
        var baseAngle = -Mathf.Pi * 0.5f;
        var spread = (rng.NextFloat() - 0.5f) * UpwardSpreadRadians;
        var bias = leftBias ? -UpwardSpreadRadians * 0.25f : UpwardSpreadRadians * 0.25f;
        var direction = Vector2.FromAngle(baseAngle + bias + spread);
        var site = leftBias ? "shrinker.wave.left" : "shrinker.wave.right";
        field.SpawnAt(DanmakuShrinkWaveBullet.Create(emitterPosition, direction * WaveSpeedPxPerSec), enemy, site, wave);
    }

    private static bool IsBulletFieldActive(DanmakuBulletField field)
    {
        if (DanmakuArenaHost.Arena?.BulletField != field)
            return false;

        var node = field.Node;
        return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
    }
}
