using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=33</c> <c>d=0</c> 爪击：扁框 7 格。预警左→右后爪击左→右，再预警右→左后爪击右→左。
/// </summary>
internal static class DanmakuMawlerClawPattern
{
    internal const int PatternId = 33;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        DanmakuMawlerStrikeOps.RunClawAsync(enemy, damagePerBullet);
}

/// <summary>
/// <c>id=34</c> <c>d=0</c> 狂乱撕扯：扁框 7 格。中向外扩、奇偶列、再从两侧向内收到第 4 格；每波前预警。
/// </summary>
internal static class DanmakuMawlerRipPattern
{
    internal const int PatternId = 34;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        DanmakuMawlerStrikeOps.RunRipAsync(enemy, damagePerBullet);
}

internal static class DanmakuMawlerStrikeOps
{
    private const float ClawWarningSeconds = 0.42f;

    private const float ClawWarningStaggerSeconds = 0.22f;

    private const float ClawHoldAfterLastWarningSeconds = 0.16f;

    private const float ClawPassGapSeconds = 0.18f;

    /// <summary>
    /// 列距约 54px、灵魂 300px/s → 横移一列约 0.18s；再留一点反应时间。
    /// 出爪间隔 = 判定时长 + 该窗口，前一列结束后才能钻进刚打过的格子。
    /// </summary>
    private const float FollowBehindMoveSeconds = 0.24f;

    private static readonly float ClawStrikeStaggerSeconds =
        DanmakuMawlerStrikeBullet.DefaultHitSeconds + FollowBehindMoveSeconds;

    private const float RipSweepWarningSeconds = 0.32f;

    private static readonly float RipSweepGapSeconds = Math.Max(
        0.08f,
        DanmakuMawlerStrikeBullet.DefaultHitSeconds + FollowBehindMoveSeconds - RipSweepWarningSeconds);

    private const float RipGroupWarningSeconds = 0.42f;

    private static readonly float RipGroupGapSeconds = Math.Max(
        0.28f,
        DanmakuMawlerStrikeBullet.DefaultHitSeconds + FollowBehindMoveSeconds - RipGroupWarningSeconds);

    private const float DrainTimeoutSeconds = DanmakuMawlerStrikeBullet.DefaultLifeSeconds + 0.2f;

    /// <summary>1-based 规格 4 → index 3，再左右对称扩出 / 收进。</summary>
    private static readonly int[][] RipExpandWaves =
    [
        [3],
        [2, 4],
        [1, 5],
        [0, 6],
    ];

    private static readonly int[][] RipGroupWaves =
    [
        [0, 2, 4, 6],
        [1, 3, 5],
        [0, 2, 4, 6],
    ];

    private static readonly int[][] RipContractWaves =
    [
        [0, 6],
        [1, 5],
        [2, 4],
        [3],
    ];

    internal static Task RunClawAsync(MonsterModel enemy, int damagePerBullet, string attackerAnim = "Attack") =>
        RunCoreAsync(enemy, damagePerBullet, RunClawTimelineAsync, attackerAnim);

    internal static Task RunRipAsync(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, RunRipTimelineAsync, "Attack");

    private static async Task RunCoreAsync(
        MonsterModel enemy,
        int damagePerBullet,
        Func<DanmakuBulletField, Rect2, MonsterModel, int, Task> timeline,
        string attackerAnim)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        DanmakuMawlerCorridor.Apply(arena);
        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        field.BeginSimulation(enemy, arena.LocalSoul);

        try
        {
            if (!enemy.Creature.IsDead)
                _ = CreatureCmd.TriggerAnim(enemy.Creature, attackerAnim, 0.35f);

            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            await timeline(field, bounds, enemy, Math.Max(1, damagePerBullet));
            await DrainAsync(field);
        }
        finally
        {
            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    private static async Task RunClawTimelineAsync(
        DanmakuBulletField field,
        Rect2 bounds,
        MonsterModel enemy,
        int damage)
    {
        if (!await RunClawPassAsync(field, bounds, enemy, damage, leftToRight: true))
            return;

        await WaitSecondsAsync(field, ClawPassGapSeconds);
        await RunClawPassAsync(field, bounds, enemy, damage, leftToRight: false);
    }

    private static async Task<bool> RunClawPassAsync(
        DanmakuBulletField field,
        Rect2 bounds,
        MonsterModel enemy,
        int damage,
        bool leftToRight)
    {
        var start = leftToRight ? 0 : DanmakuMawlerCorridor.ColumnCount - 1;
        var end = leftToRight ? DanmakuMawlerCorridor.ColumnCount : -1;
        var step = leftToRight ? 1 : -1;

        for (var column = start; column != end; column += step)
        {
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return false;

            WarnColumns(bounds, [column], ClawWarningSeconds);
            await WaitSecondsAsync(field, ClawWarningStaggerSeconds);
        }

        await WaitSecondsAsync(field, ClawHoldAfterLastWarningSeconds);

        for (var column = start; column != end; column += step)
        {
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return false;

            StrikeColumns(field, bounds, enemy, [column], damage);
            await WaitSecondsAsync(field, ClawStrikeStaggerSeconds);
        }

        return true;
    }

    private static async Task RunRipTimelineAsync(
        DanmakuBulletField field,
        Rect2 bounds,
        MonsterModel enemy,
        int damage)
    {
        if (!await RunWaveListAsync(
                field, bounds, enemy, damage, RipExpandWaves, RipSweepWarningSeconds, RipSweepGapSeconds))
            return;

        if (!await RunWaveListAsync(
                field, bounds, enemy, damage, RipGroupWaves, RipGroupWarningSeconds, RipGroupGapSeconds))
            return;

        await RunWaveListAsync(
            field, bounds, enemy, damage, RipContractWaves, RipSweepWarningSeconds, RipSweepGapSeconds);
    }

    private static async Task<bool> RunWaveListAsync(
        DanmakuBulletField field,
        Rect2 bounds,
        MonsterModel enemy,
        int damage,
        int[][] waves,
        float warningSeconds,
        float gapSeconds)
    {
        foreach (var columns in waves)
        {
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return false;

            await WarnColumnsAsync(bounds, columns, warningSeconds);
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return false;

            StrikeColumns(field, bounds, enemy, columns, damage);
            await WaitSecondsAsync(field, gapSeconds);
        }

        return true;
    }

    private static void WarnColumns(Rect2 bounds, IReadOnlyList<int> columns, float seconds)
    {
        var interior = DanmakuArenaHost.Arena?.Interior;
        if (interior == null)
            return;

        var specs = new List<DanmakuExclamationWarning.Spec>(columns.Count);
        foreach (var column in columns)
            specs.Add(DanmakuExclamationWarning.ForRegion(
                DanmakuMawlerCorridor.GetColumnRect(bounds, column),
                seconds));

        _ = DanmakuExclamationWarning.PlayAllAsync(interior, specs);
    }

    private static Task WarnColumnsAsync(Rect2 bounds, IReadOnlyList<int> columns, float seconds)
    {
        var interior = DanmakuArenaHost.Arena?.Interior;
        if (interior == null)
            return Task.CompletedTask;

        var specs = new List<DanmakuExclamationWarning.Spec>(columns.Count);
        foreach (var column in columns)
            specs.Add(DanmakuExclamationWarning.ForRegion(
                DanmakuMawlerCorridor.GetColumnRect(bounds, column),
                seconds));

        return DanmakuExclamationWarning.PlayAllAsync(interior, specs);
    }

    private static void StrikeColumns(
        DanmakuBulletField field,
        Rect2 bounds,
        MonsterModel enemy,
        IReadOnlyList<int> columns,
        int damage)
    {
        DanmakuCombatSounds.PlayScratch();
        foreach (var column in columns)
        {
            field.Spawn(
                DanmakuMawlerStrikeBullet.Create(
                    DanmakuMawlerCorridor.GetColumnRect(bounds, column),
                    damage,
                    flipHorizontal: column % 2 == 1),
                enemy, "mawler.strike.column");
        }
    }

    private static async Task DrainAsync(DanmakuBulletField field)
    {
        var elapsed = 0f;
        while (field.HasActiveBullets && elapsed < DrainTimeoutSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field))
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

    private static bool IsFieldActive(DanmakuBulletField field) =>
        DanmakuArenaHost.Arena?.BulletField == field;
}
