using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=71</c> <c>d=0</c> 甩动：下三分之一蛆虫床，三列中点漏斗涌起撞顶，爆出可吸附的蛆虫 X。共 4 次。
/// </summary>
internal static class DanmakuPhrogLashPattern
{
    internal const int PatternId = 71;

    private const int SurgeCount = 4;

    private const int ColumnCount = 3;

    private const int SurgeMaggotCount = 52;

    private const int BurstXCount = 12;

    private const float WarningSeconds = 0.55f;

    private const float RiseDurationSeconds = 0.5f;

    private const float SpawnStaggerSeconds = 0.14f;

    private const float FallWaitMaxSeconds = 2.4f;

    private const float AfterFallGapSeconds = 0.12f;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet);

    private static async Task RunCoreAsync(MonsterModel enemy, int unusedDamage)
    {
        _ = unusedDamage;
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        field.ConfigureBounds(bounds);
        DanmakuPhrogInfectionHost.EnsureAttached(arena, enemy);
        if (DanmakuPhrogInfectionHost.HasCoveredThisCombat)
            DanmakuPhrogInfectionHost.CompleteCover(arena);

        DanmakuPhrogUnderCoverHost.EnsureAttached(arena, enemy);
        field.BeginSimulation(enemy, arena.LocalSoul);

        try
        {
            if (!enemy.Creature.IsDead)
            {
                var entry = enemy.Id.Entry.ToLowerInvariant();
                SfxCmd.Play($"event:/sfx/enemy/enemy_attacks/{entry}/{entry}_attack");
                _ = CreatureCmd.TriggerAnim(enemy.Creature, "Attack", 0f);
            }

            var lastColumn = -1;
            var rng = DanmakuPatternRandom.Create("phrog.lash");
            for (var surge = 0; surge < SurgeCount; surge++)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!IsFieldActive(field) || enemy.Creature.IsDead)
                    break;

                var column = NextColumn(lastColumn, rng);
                lastColumn = column;
                await RunOneSurgeAsync(field, bounds, enemy, column, surge, rng);
            }
        }
        finally
        {
            DanmakuPhrogUnderCoverHost.Dispose();
            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    private static async Task RunOneSurgeAsync(
        DanmakuBulletField field,
        Rect2 bounds,
        MonsterModel enemy,
        int column,
        int surge,
        Random rng)
    {
        var columnW = bounds.Size.X / ColumnCount;
        var colLeft = bounds.Position.X + column * columnW;
        var origin = new Vector2(colLeft + columnW * 0.5f, CoverTopY(bounds));
        var topY = bounds.Position.Y + 6f;
        var pathRect = new Rect2(colLeft, bounds.Position.Y, columnW, origin.Y - bounds.Position.Y);

        await DanmakuExclamationWarning.PlayInArenaAsync(
            DanmakuExclamationWarning.ForRegion(pathRect, WarningSeconds));

        if (!IsFieldActive(field) || enemy.Creature.IsDead)
            return;

        SpawnSurge(field, enemy, origin, topY, columnW, surge, rng);
        await WaitSecondsAsync(field, RiseDurationSeconds);

        if (!IsFieldActive(field) || enemy.Creature.IsDead)
            return;

        DropRisingSurge(field);
        DanmakuCombatSounds.PlayPhrogLandImpact();
        NGame.Instance?.ScreenShake(ShakeStrength.Medium, ShakeDuration.Short);
        SpawnBurstX(field, enemy, origin.X, topY, surge, rng);

        await WaitUntilSurgeFallenAsync(field);
        await WaitSecondsAsync(field, AfterFallGapSeconds);
    }

    private static void SpawnSurge(
        DanmakuBulletField field,
        MonsterModel enemy,
        Vector2 origin,
        float topY,
        float columnW,
        int surge,
        Random rng)
    {
        var bowlRadius = columnW * 0.38f;
        var spawnOrigin = new Vector2(origin.X, origin.Y + 6f);
        field.SpawnAt(
            DanmakuMaggotSurgeBullet.CreateVolume(
                spawnOrigin,
                topY,
                bowlRadius,
                RiseDurationSeconds),
            enemy, "phrog.lash.surge-volume", (uint)surge);
        for (var i = 0; i < SurgeMaggotCount; i++)
        {
            var variant = i % 2;
            var size = DanmakuMaggotSurgeBullet.ResolveVisualSize(variant);
            var lateral = SampleLateral(rng);
            var delay = (float)rng.NextDouble() * SpawnStaggerSeconds;
            field.SpawnAt(
                DanmakuMaggotSurgeBullet.Create(
                    spawnOrigin,
                    topY,
                    lateral,
                    delay,
                    RiseDurationSeconds,
                    bowlRadius,
                    variant,
                    size),
                enemy, "phrog.lash.surge-maggot", (uint)(surge * SurgeMaggotCount + i));
        }
    }

    private static void SpawnBurstX(
        DanmakuBulletField field, MonsterModel enemy, float impactX, float topY, int surge, Random rng)
    {
        for (var i = 0; i < BurstXCount; i++)
        {
            var variant = i % 2;
            var size = DanmakuMaggotXBullet.ResolveVisualSize(variant);
            var spread = (i + 0.5f) / BurstXCount * 2f - 1f;
            var speedX = spread * (110f + (float)rng.NextDouble() * 50f);
            var speedY = 50f + (float)rng.NextDouble() * 90f;
            var pos = new Vector2(impactX - size.X * 0.5f, topY);
            field.SpawnAt(DanmakuMaggotXBullet.Create(pos, new Vector2(speedX, speedY), variant, size), enemy, "phrog.lash.burst-maggot",
                (uint)(surge * BurstXCount + i));
        }
    }

    private static void DropRisingSurge(DanmakuBulletField field)
    {
        field.ForEachUnconsumed(bullet =>
        {
            if (bullet.MaggotSurgeRuntime is not { } rt)
                return;

            DanmakuMaggotSurgeBullet.BeginFall(bullet, rt);
        });
    }

    private static async Task WaitUntilSurgeFallenAsync(DanmakuBulletField field)
    {
        var elapsed = 0f;
        while (elapsed < FallWaitMaxSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field))
                return;

            if (!field.AnyUnconsumed(static b =>
                    b.TypeId == DanmakuMaggotSurgeBullet.TypeId && b.FadeOutElapsed == null))
                return;

            elapsed += await DanmakuFrameWait.NextDeltaAsync();
        }
    }

    private static async Task WaitSecondsAsync(DanmakuBulletField field, float seconds)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field))
                return;

            elapsed += await DanmakuFrameWait.NextDeltaAsync();
        }
    }

    private static float CoverTopY(Rect2 bounds) =>
        bounds.End.Y - bounds.Size.Y / 3f;

    private static int NextColumn(int lastColumn, Random rng)
    {
        if (lastColumn < 0)
            return rng.Next(ColumnCount);

        return (lastColumn + 1 + rng.Next(ColumnCount - 1)) % ColumnCount;
    }

    private static float SampleLateral(Random rng)
    {
        var triangular = (float)(rng.NextDouble() + rng.NextDouble() - 1.0);
        return Mathf.Clamp(triangular, -1f, 1f);
    }

    private static bool IsFieldActive(DanmakuBulletField field) =>
        DanmakuArenaHost.Arena?.BulletField == field;
}
