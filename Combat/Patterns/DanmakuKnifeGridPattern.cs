using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=2 difficulty=0</c>：小刀井字格。轨迹预警 → 依次冒出 → 0.8s 横穿；6s 内重复；相位偏移。
/// </summary>
internal static class DanmakuKnifeGridPattern
{
    private const float DrFps = 30f;

    private const float FrameSeconds = 1f / DrFps;

    internal const float DurationSeconds = 180f * FrameSeconds;

    private const float WarningSeconds = DanmakuTrajectoryWarning.DurationSeconds;

    private const float SpawnWindowSeconds = WarningSeconds;

    private const float SweepSeconds = 0.8f;

    private const float WaveIntervalSeconds = 27f * FrameSeconds;

    private const int LinesPerDirection = 4;

    private const int MaxLinesPerDirection = 7;

    private const float VisualScale = 0.67f;

    private const float GrayFlashSeconds = FrameSeconds;

    private readonly record struct ArenaScale(
        float SquareHalfExtent,
        float SweepEntryMarginPx,
        float FadeMarginPx,
        float OffScreenMarginPx);

    private readonly record struct WaveConfig(
        bool VerticalTopToBottom,
        bool HorizontalLeftToRight,
        bool VerticalSpawnLeftToRight,
        bool HorizontalSpawnTopToBottom,
        float PhaseOffsetPx);

    private enum LineKind
    {
        Vertical,
        Horizontal,
    }

    private readonly record struct GridLine(
        LineKind Kind,
        uint Slot,
        float Coordinate,
        float DirectionRadians,
        DanmakuTrajectoryWarning.Spec Warning);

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
            var nextWaveAt = 0f;
            var waveIndex = 0u;

            while (elapsed < DurationSeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();

                if (!IsBulletFieldActive(field))
                    return;

                if (elapsed >= nextWaveAt)
                {
                    var wave = SampleWave(rng, scale);
                    _ = SpawnWaveAsync(field, bounds, wave, scale, damagePerBullet, enemy, waveIndex++);
                    nextWaveAt += WaveIntervalSeconds;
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

    private static WaveConfig SampleWave(Rng rng, ArenaScale scale)
    {
        var spacing = scale.SquareHalfExtent * 2f / (MaxLinesPerDirection + 1);
        var phaseOffset = (rng.NextFloat() - 0.5f) * spacing;
        return new WaveConfig(
            VerticalTopToBottom: rng.NextBool(),
            HorizontalLeftToRight: rng.NextBool(),
            VerticalSpawnLeftToRight: rng.NextBool(),
            HorizontalSpawnTopToBottom: rng.NextBool(),
            PhaseOffsetPx: phaseOffset);
    }

    private static async Task SpawnWaveAsync(
        DanmakuBulletField field,
        Rect2 bounds,
        WaveConfig wave,
        ArenaScale scale,
        int damagePerBullet,
        MonsterModel enemy,
        uint waveIndex)
    {
        var lines = BuildLines(bounds, wave, scale);
        if (lines.Count == 0)
            return;

        var warningSpecs = lines.Select(static line => line.Warning).ToArray();
        var interior = DanmakuArenaHost.Arena?.Interior;
        if (interior != null)
            await DanmakuTrajectoryWarning.PlayAllAsync(interior, warningSpecs);

        await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();

        if (!IsBulletFieldActive(field))
            return;

        var orderedLines = OrderLines(lines, wave);
        var spawnInterval = orderedLines.Count <= 1
            ? 0f
            : SpawnWindowSeconds / (orderedLines.Count - 1);

        for (var index = 0; index < orderedLines.Count; index++)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();

            if (!IsBulletFieldActive(field))
                return;

            if (index > 0)
                await DanmakuFrameWait.WaitSecondsAsync(spawnInterval);

            var line = orderedLines[index];
            var spawnAnchor = GetSpawnAnchor(bounds, line, scale);
            var sweepDistance = GetSweepDistance(bounds, line, scale);
            var moveSpeed = sweepDistance / SweepSeconds;

            var site = line.Kind == LineKind.Vertical ? "knife.grid.vertical" : "knife.grid.horizontal";
            if (field.SpawnAt(DanmakuKnifeFanBullet.CreateGridSweep(
                    spawnAnchor,
                    line.DirectionRadians,
                    GrayFlashSeconds,
                    moveSpeed,
                    damagePerBullet,
                    scale.FadeMarginPx,
                    scale.OffScreenMarginPx,
                    VisualScale,
                    VisualScale), enemy, site, (waveIndex << 8) | line.Slot) != null)
                DanmakuCombatSounds.PlayKnifeSpawn();
        }

        DanmakuCombatSounds.PlayKnifeWaveComplete();
    }

    private static List<GridLine> BuildLines(Rect2 bounds, WaveConfig wave, ArenaScale scale)
    {
        var center = bounds.GetCenter();
        var half = scale.SquareHalfExtent;
        var square = new Rect2(center - Vector2.One * half, Vector2.One * half * 2f);
        var spacing = square.Size.X / (LinesPerDirection + 1);
        var lines = new List<GridLine>(LinesPerDirection * 2);

        for (var index = 1; index <= LinesPerDirection; index++)
        {
            var x = square.Position.X + spacing * index + wave.PhaseOffsetPx;
            if (x >= square.Position.X && x <= square.Position.X + square.Size.X)
            {
                var verticalDirection = wave.VerticalTopToBottom ? Mathf.Pi * 0.5f : -Mathf.Pi * 0.5f;
                lines.Add(new GridLine(
                    LineKind.Vertical,
                    (uint)index,
                    x,
                    verticalDirection,
                    DanmakuTrajectoryWarning.VerticalLine(x, bounds)));
            }
        }

        for (var index = 1; index <= LinesPerDirection; index++)
        {
            var y = square.Position.Y + spacing * index + wave.PhaseOffsetPx;
            if (y >= square.Position.Y && y <= square.Position.Y + square.Size.Y)
            {
                var horizontalDirection = wave.HorizontalLeftToRight ? 0f : Mathf.Pi;
                lines.Add(new GridLine(
                    LineKind.Horizontal,
                    (uint)index,
                    y,
                    horizontalDirection,
                    DanmakuTrajectoryWarning.HorizontalLine(y, bounds)));
            }
        }

        return lines;
    }

    private static List<GridLine> OrderLines(IReadOnlyList<GridLine> lines, WaveConfig wave)
    {
        var vertical = lines
            .Where(static line => line.Kind == LineKind.Vertical)
            .ToList();
        var horizontal = lines
            .Where(static line => line.Kind == LineKind.Horizontal)
            .ToList();

        vertical.Sort(wave.VerticalSpawnLeftToRight
            ? static (a, b) => a.Coordinate.CompareTo(b.Coordinate)
            : static (a, b) => b.Coordinate.CompareTo(a.Coordinate));

        horizontal.Sort(wave.HorizontalSpawnTopToBottom
            ? static (a, b) => a.Coordinate.CompareTo(b.Coordinate)
            : static (a, b) => b.Coordinate.CompareTo(a.Coordinate));

        var ordered = new List<GridLine>(vertical.Count + horizontal.Count);
        ordered.AddRange(vertical);
        ordered.AddRange(horizontal);
        return ordered;
    }

    private static Vector2 GetSpawnAnchor(Rect2 bounds, GridLine line, ArenaScale scale)
    {
        var margin = scale.SweepEntryMarginPx;
        return line.Kind switch
        {
            LineKind.Vertical when line.DirectionRadians > 0f =>
                new Vector2(line.Coordinate, bounds.Position.Y - margin),
            LineKind.Vertical =>
                new Vector2(line.Coordinate, bounds.Position.Y + bounds.Size.Y + margin),
            LineKind.Horizontal when Mathf.IsZeroApprox(line.DirectionRadians) =>
                new Vector2(bounds.Position.X - margin, line.Coordinate),
            _ =>
                new Vector2(bounds.Position.X + bounds.Size.X + margin, line.Coordinate),
        };
    }

    private static float GetSweepDistance(Rect2 bounds, GridLine line, ArenaScale scale)
    {
        var margin = scale.SweepEntryMarginPx;
        return line.Kind == LineKind.Vertical
            ? bounds.Size.Y + margin * 2f
            : bounds.Size.X + margin * 2f;
    }

    private static ArenaScale ComputeArenaScale(Rect2 bounds)
    {
        var arenaSize = Mathf.Min(bounds.Size.X, bounds.Size.Y);
        var half = arenaSize * 0.5f;

        return new ArenaScale(
            SquareHalfExtent: half * 0.92f,
            SweepEntryMarginPx: arenaSize * 0.12f,
            FadeMarginPx: arenaSize * 0.15f,
            OffScreenMarginPx: arenaSize * 0.24f);
    }

    private static bool IsBulletFieldActive(DanmakuBulletField field) =>
        DanmakuArenaHost.Arena?.BulletField == field
        && GodotObject.IsInstanceValid(field.Node);
}
