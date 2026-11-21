using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=73</c> <c>d=0</c> 扭动：每只有扭动意图的扭动虫从框顶掉 2 轮感染蛆（每轮 2 只）。
/// 多名同时扭动共用一场；轮间隔 2.5s。
/// </summary>
internal static class DanmakuPhrogWrigglePattern
{
    internal const int PatternId = 73;

    internal const int MaggotsPerWave = 2;

    internal const int WavesPerWriggler = 2;

    private const float WaveIntervalSeconds = 2.5f;

    private const float MaggotDrainSeconds = 2.2f;

    private static readonly object SharedLock = new();

    private static Task? _sharedRun;

    private static int _participants;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet)
    {
        _ = damagePerBullet;
        Task run;
        lock (SharedLock)
        {
            _participants++;
            if (_sharedRun != null)
                return _sharedRun;

            _sharedRun = RunCoreAsync(enemy);
            run = _sharedRun;
        }

        return AwaitAndClearAsync(run);
    }

    private static async Task AwaitAndClearAsync(Task run)
    {
        try
        {
            await run;
        }
        finally
        {
            lock (SharedLock)
            {
                if (_sharedRun == run)
                {
                    _sharedRun = null;
                    _participants = 0;
                }
            }
        }
    }

    private static async Task RunCoreAsync(MonsterModel enemy)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        field.ConfigureBounds(bounds);
        DanmakuPhrogInfectionHost.EnsureAttached(arena, enemy);
        if (DanmakuPhrogInfectionHost.HasCoveredThisCombat)
            DanmakuPhrogInfectionHost.CompleteCover(arena);

        field.BeginSimulation(enemy, arena.LocalSoul);

        try
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            _ = await DanmakuFrameWait.NextDeltaAsync();

            int waves;
            lock (SharedLock)
                waves = Math.Max(1, _participants) * WavesPerWriggler;

            var variant = 0;
            var rng = DanmakuPatternRandom.Create("phrog.wriggle.spawns");
            for (var wave = 0; wave < waves; wave++)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!IsFieldActive(field) || enemy.Creature.IsDead)
                    return;

                for (var i = 0; i < MaggotsPerWave; i++)
                {
                    DanmakuMaggotBullet.SpawnFallingFromTop(field, bounds, enemy, variant, rng, (uint)(wave * MaggotsPerWave + i));
                    variant = 1 - variant;
                }

                var elapsed = 0f;
                while (elapsed < WaveIntervalSeconds)
                {
                    await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                    if (!IsFieldActive(field))
                        return;

                    elapsed += await DanmakuFrameWait.NextDeltaAsync();
                }
            }

            var drain = 0f;
            while (drain < MaggotDrainSeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!IsFieldActive(field))
                    return;

                drain += await DanmakuFrameWait.NextDeltaAsync();
            }
        }
        finally
        {
            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    private static bool IsFieldActive(DanmakuBulletField field) =>
        DanmakuArenaHost.Arena?.BulletField == field;
}
