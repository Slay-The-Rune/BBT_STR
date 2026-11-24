using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=72</c> <c>d=0</c> 污秽啃咬：上下蛆虫堆，中间两行缩小扭动虫对向走。
/// 场上扭动虫越多，同行间隙越小；4 只时最小间隙为 1.5 灵魂宽。
/// </summary>
internal static class DanmakuPhrogBitePattern
{
    internal const int PatternId = 72;

    private const float DurationSeconds = 5.6f;

    private const float PatternStartInvulnSeconds = 1f;

    private const float WalkSpeedPxPerSec = 96f;

    private const float LanePaddingPx = 4f;

    private const float MinGapSoulWidths = 1.5f;

    private const float MaxGapSoulWidths = 4.5f;

    private const int MaxWrigglerCount = 4;

    private static readonly object SharedLock = new();

    private static Task? _sharedRun;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet)
    {
        Task run;
        lock (SharedLock)
        {
            if (_sharedRun != null)
                return _sharedRun;

            _sharedRun = RunCoreAsync(enemy, damagePerBullet);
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
                    _sharedRun = null;
            }
        }
    }

    private static async Task RunCoreAsync(MonsterModel enemy, int damagePerBullet)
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

        var layout = ComputeLayout(bounds);
        DanmakuPhrogUnderCoverHost.EnsureTopAndBottom(arena, enemy, layout.BedHeight);
        field.BeginSimulation(enemy, arena.LocalSoul);
        DanmakuInvulnerability.GrantSouls(arena.Souls, PatternStartInvulnSeconds);

        try
        {
            if (!enemy.Creature.IsDead)
            {
                var entry = enemy.Id.Entry.ToLowerInvariant();
                SfxCmd.Play($"event:/sfx/enemy/enemy_attacks/{entry}/{entry}_attack");
                _ = CreatureCmd.TriggerAnim(enemy.Creature, "Attack", 0.15f);
            }

            var damage = Math.Max(1, damagePerBullet);
            SpawnLane(field, enemy, bounds, layout, upper: true, damage);
            SpawnLane(field, enemy, bounds, layout, upper: false, damage);

            await WaitSecondsAsync(field, enemy, DurationSeconds);
        }
        finally
        {
            if (IsFieldActive(field))
            {
                // 并行扭动（id=73）仍占用租约时，行走虫继续走，等最后一场 EndSimulation 再清。
                field.EndSimulation();
            }
        }
    }

    private static Layout ComputeLayout(Rect2 bounds)
    {
        var laneH = Mathf.Clamp(bounds.Size.Y * 0.168f, 48f, 64f);
        var corridor = laneH * 2f + LanePaddingPx;
        var bedH = Mathf.Max(72f, (bounds.Size.Y - corridor) * 0.5f);
        var innerTop = bounds.Position.Y + bedH;
        var innerBottom = bounds.End.Y - bedH;
        var upperCenterY = innerTop + laneH * 0.5f;
        var lowerCenterY = innerBottom - laneH * 0.5f;
        var visual = new Vector2(
            NativeWidthFor(laneH),
            laneH);
        var hitbox = ComputeHitbox(visual, upperCenterY, lowerCenterY);
        return new Layout(bedH, laneH, upperCenterY, lowerCenterY, visual, hitbox);
    }

    /// <summary>
    /// 宽度贴虫身，方便从空档钻；高度让两行竖缝小于灵魂，站在夹缝里会被至少一行扫到。
    /// </summary>
    private static Vector2 ComputeHitbox(Vector2 visual, float upperCenterY, float lowerCenterY)
    {
        var width = visual.X * DanmakuWrigglerWalkerBullet.HitboxWidthScale;
        var laneDistance = lowerCenterY - upperCenterY;
        var height = Mathf.Max(
            visual.Y * 0.5f,
            laneDistance - DanmakuSoul.HitboxSize.Y * 0.6f);
        return new Vector2(width, height);
    }

    private static float NativeWidthFor(float laneH) =>
        DanmakuWrigglerWalkerBullet.NativeBoundsWidth
        * (laneH / DanmakuWrigglerWalkerBullet.NativeBoundsHeight);

    private static void SpawnLane(
        DanmakuBulletField field,
        MonsterModel enemy,
        Rect2 bounds,
        Layout layout,
        bool upper,
        int damage)
    {
        var alive = CountAliveWrigglers(enemy);
        var gap = GapForCount(alive);
        var bodyW = layout.VisualSize.X;
        var left = bounds.Position.X;
        var right = bounds.End.X;
        var period = bounds.Size.X + bodyW;
        var count = Math.Max(2, Mathf.RoundToInt(period / (bodyW + gap)));
        var spacing = period / count;
        var speed = upper ? WalkSpeedPxPerSec : -WalkSpeedPxPerSec;
        var centerY = upper ? layout.UpperCenterY : layout.LowerCenterY;
        var y = centerY - layout.VisualSize.Y * 0.5f;
        var phase = upper ? 0f : spacing * 0.5f;
        var origin = left - bodyW;
        for (var i = 0; i < count; i++)
        {
            var x = origin + Mathf.PosMod(i * spacing + phase, period);
            field.Spawn(
                DanmakuWrigglerWalkerBullet.Create(
                    new Vector2(x, y),
                    layout.VisualSize,
                    layout.HitboxSize,
                    speed,
                    left,
                    right,
                    faceRight: upper,
                    damage),
                enemy, "phrog.bite.wriggler");
        }
    }

    internal static float GapForCount(int aliveCount)
    {
        var n = Mathf.Clamp(aliveCount, 1, MaxWrigglerCount);
        var t = (n - 1) / (float)(MaxWrigglerCount - 1);
        var min = DanmakuSoul.HitboxSize.X * MinGapSoulWidths;
        var max = DanmakuSoul.HitboxSize.X * MaxGapSoulWidths;
        return Mathf.Lerp(max, min, t);
    }

    internal static int CountAliveWrigglers(MonsterModel enemy)
    {
        var combatState = enemy.CombatState;
        if (combatState == null)
            return 1;

        var count = 0;
        foreach (var creature in combatState.Enemies)
        {
            if (creature.IsAlive && creature.Monster is Wriggler)
                count++;
        }

        return Math.Max(1, count);
    }

    private static async Task WaitSecondsAsync(DanmakuBulletField field, MonsterModel enemy, float seconds)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            elapsed += await DanmakuFrameWait.NextDeltaAsync();
        }
    }

    private static bool IsFieldActive(DanmakuBulletField field) =>
        DanmakuArenaHost.Arena?.BulletField == field;

    private readonly record struct Layout(
        float BedHeight,
        float LaneHeight,
        float UpperCenterY,
        float LowerCenterY,
        Vector2 VisualSize,
        Vector2 HitboxSize);
}
