using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=12</c>：三连射×N 组（组内 0.1s，组间隔 1s）；目标 = 过去 / 现在 / 预判。
/// 与缩小甲虫同场时多 5 组（+15 发）。
/// </summary>
internal static class DanmakuFuzzyWurmAcidPattern
{
    private const float AimHistorySeconds = 0.6f;

    /// <summary>第三发：预判灵魂未来位置的提前量。</summary>
    private const float AimFutureSeconds = 1.5f;

    private const float FallbackLaunchSeconds = 0.55f;

    private const int BaseVolleyCount = 3;

    /// <summary>与缩小甲虫同场时追加的组数（每组 3 发 → +15 发）。</summary>
    private const int ExtraVolleysWithShrinker = 5;

    private const int ShotsPerVolley = 3;

    /// <summary>同一组内两发间隔。</summary>
    private const float ShotGapSeconds = 0.1f;

    /// <summary>两组连射起始时刻的间隔（秒）。</summary>
    private const float VolleyIntervalSeconds = 1f;

    /// <summary>末组后再留的 drain 余量（秒）。</summary>
    private const float DurationTailSeconds = 2.2f;

    // ——— 弹道调参（改完重编即可；数值越大弧越高 / 飞得越久）———
    /// <summary>飞行时长（秒）。越小越快。</summary>
    private const float ArcFlightSeconds = 0.8f;

    /// <summary>弧顶相对 start/aim 较高点再抬高（px）。越大弧越高。</summary>
    private const float ArcApexLiftPx = 1400f;

    /// <summary>无嘴坐标时的兜底：相对可玩区上沿再往上抬多少。</summary>
    private const float SpawnAbovePlayablePx = 200f;
    // ————————————————————————————————————————————————

    private enum AimKind
    {
        Past,
        Present,
        Future,
    }

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet);

    internal static async Task RunAsync(MonsterModel enemy, int damagePerBullet)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        var volleyCount = ResolveVolleyCount(enemy);
        var durationSeconds = (volleyCount - 1) * VolleyIntervalSeconds + DurationTailSeconds;

        field.ConfigureBounds(bounds);
        field.BeginSimulation(enemy, arena.LocalSoul);

        try
        {
            var startMsec = DanmakuTimeStopController.WorldMsec;
            var volleysFired = 0;

            while (volleysFired < volleyCount)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();

                if (!IsBulletFieldActive(field))
                    return;

                if (enemy.Creature.IsDead)
                    break;

                var elapsed = (DanmakuTimeStopController.WorldMsec - startMsec) / 1000f;
                if (elapsed >= durationSeconds)
                    break;

                var nextVolleyAt = volleysFired * VolleyIntervalSeconds;
                if (elapsed + 0.0001f < nextVolleyAt)
                {
                    _ = await DanmakuFrameWait.NextClampedDeltaAsync();
                    continue;
                }

                await FireVolleyAsync(enemy, field, bounds, damagePerBullet);
                volleysFired++;
            }

            while (field.HasActiveBullets || DanmakuFuzzyWurmAcidVisual.IsSuppressingVanillaAcid)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();

                if (!IsBulletFieldActive(field))
                    return;

                if ((DanmakuTimeStopController.WorldMsec - startMsec) / 1000f >= durationSeconds + 2f
                    && !field.HasActiveBullets)
                    break;

                _ = await DanmakuFrameWait.NextClampedDeltaAsync();
            }
        }
        finally
        {
            ClearSoulSlows(arena);
            if (IsBulletFieldActive(field))
                field.EndSimulation();
        }
    }

    /// <summary>单飞时 3 组；与存活缩小甲虫同场时 8 组（+15 发）。</summary>
    private static int ResolveVolleyCount(MonsterModel enemy) =>
        HasAliveShrinkerAlly(enemy)
            ? BaseVolleyCount + ExtraVolleysWithShrinker
            : BaseVolleyCount;

    private static bool HasAliveShrinkerAlly(MonsterModel enemy)
    {
        var combatState = enemy.CombatState;
        if (combatState == null)
            return false;

        var self = enemy.Creature;
        foreach (var other in combatState.Enemies)
        {
            if (!other.IsAlive || other == self)
                continue;

            if (other.Monster is ShrinkerBeetle)
                return true;
        }

        return false;
    }

    /// <summary>一次 Attack：视觉上连喷 3 发（0.1s），目标 past / present / future。</summary>
    private static async Task FireVolleyAsync(
        MonsterModel enemy,
        DanmakuBulletField field,
        Rect2 bounds,
        int damagePerBullet)
    {
        // 动画瞄准用「现在」；三发目标在 launch_start 时快照。
        DanmakuMonsterAnchor.TryAimFuzzyWurmAtFieldPoint(enemy, ResolveAimPoint(bounds, AimKind.Present));

        await DanmakuFuzzyWurmAcidVisual.PlayAttackAndSpawnAsync(
            enemy,
            onLaunchStartAsync: async () =>
            {
                if (!IsBulletFieldActive(field))
                    return;

                var aims = CaptureVolleyAims(bounds);
                for (var i = 0; i < ShotsPerVolley; i++)
                {
                    if (!IsBulletFieldActive(field) || enemy.Creature.IsDead)
                        return;

                    DanmakuMonsterAnchor.TryAimFuzzyWurmAtFieldPoint(enemy, aims[i]);
                    SpawnAcidBullet(enemy, field, bounds, damagePerBullet, aims[i]);

                    if (i < ShotsPerVolley - 1)
                        await DanmakuFrameWait.WaitSecondsAsync(ShotGapSeconds);
                }
            },
            fallbackLaunchSeconds: FallbackLaunchSeconds,
            postLaunchSuppressSeconds: DanmakuFuzzyWurmAcidVisual.SuppressAfterLaunchSeconds,
            awaitPostSuppress: false);
    }

    private static Vector2[] CaptureVolleyAims(Rect2 bounds) =>
    [
        ResolveAimPoint(bounds, AimKind.Past),
        ResolveAimPoint(bounds, AimKind.Present),
        ResolveAimPoint(bounds, AimKind.Future),
    ];

    private static void SpawnAcidBullet(
        MonsterModel enemy,
        DanmakuBulletField field,
        Rect2 bounds,
        int damagePerBullet,
        Vector2 aim)
    {
        var mouth = DanmakuMonsterAnchor.TryGetSpitMouthFieldLocal(enemy);
        var start = ResolveSpitSpawn(mouth, bounds);

        var bullet = DanmakuAcidGoopBullet.CreateArc(
            start,
            aim,
            damagePerBullet,
            flightSeconds: ArcFlightSeconds,
            apexLiftPx: ArcApexLiftPx);
        var spawned = field.Spawn(bullet, enemy, "fuzzy-wurm.acid");
        MainFile.Logger.Info(
            $"FuzzyWurm acid volley spawn={(spawned != null)} mouth={(mouth.HasValue)} " +
            $"start=({start.X:0},{start.Y:0}) aim=({aim.X:0},{aim.Y:0}) " +
            $"flight={ArcFlightSeconds:0.##}s apexLift={ArcApexLiftPx:0}");
    }

    private static Vector2 ResolveSpitSpawn(Vector2? mouth, Rect2 bounds)
    {
        if (mouth is { } m)
        {
            var x = Mathf.Clamp(m.X, bounds.Position.X - 80f, bounds.End.X + 280f);
            var y = Mathf.Clamp(m.Y, bounds.Position.Y - 280f, bounds.End.Y + 80f);
            return new Vector2(x, y);
        }

        return new Vector2(bounds.End.X + 36f, bounds.Position.Y - SpawnAbovePlayablePx);
    }

    private static Vector2 ResolveAimPoint(Rect2 bounds, AimKind kind)
    {
        var soul = DanmakuArenaHost.Arena?.LocalSoul;
        if (soul == null || !GodotObject.IsInstanceValid(soul.Node))
            return bounds.GetCenter();

        return kind switch
        {
            AimKind.Past => soul.GetTrailSampleCenterAgo(AimHistorySeconds),
            AimKind.Present => soul.GetTrailSampleCenter(),
            AimKind.Future => ClampToBounds(soul.GetTrailSampleCenterAhead(AimFutureSeconds), bounds),
            _ => soul.GetTrailSampleCenter(),
        };
    }

    private static Vector2 ClampToBounds(Vector2 point, Rect2 bounds)
    {
        var x = Mathf.Clamp(point.X, bounds.Position.X, bounds.End.X);
        var y = Mathf.Clamp(point.Y, bounds.Position.Y, bounds.End.Y);
        return new Vector2(x, y);
    }

    private static void ClearSoulSlows(DanmakuArena arena)
    {
        foreach (var soul in arena.Souls)
            soul.ClearStackedSpeedMultiplier();
    }

    private static bool IsBulletFieldActive(DanmakuBulletField field)
    {
        if (DanmakuArenaHost.Arena?.BulletField != field)
            return false;

        var node = field.Node;
        return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
    }
}
