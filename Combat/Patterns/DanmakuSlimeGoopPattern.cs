using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=16/17</c> 状态黏液：飞近灵魂后裂成 3 份散开痕迹。
/// <c>id=18</c> 伤害团块：瞄准吐出当时的灵魂位置。
/// <c>id=19</c> 枝中黏糊：从身上朝灵魂先前位置吐 1 颗，共 3 次。
/// <c>id=20</c> 枝中戳刺：更快的伤害球，一次 2 颗共 2 次；离灵魂较远时裂成 2 颗。
/// </summary>
internal static class DanmakuSlimeGoopPattern
{
    internal const int PatternId = 16;

    internal const int StickyPatternId = 17;

    internal const int ClumpPatternId = 18;

    internal const int TwigStickyPatternId = 19;

    internal const int PokeyPatternId = 20;

    private const float CastWindupSeconds = 0.18f;

    private const float ThrowSpeedPxPerSec = 280f;

    private const float MinFlightSeconds = 0.28f;

    private const float MaxFlightSeconds = 0.7f;

    private const float SlideSpeedPxPerSec = 160f;

    private const float MinSlidePx = 16f;

    private const float MaxSlidePx = 28f;

    private const float MinSlideSeconds = 0.16f;

    private const float MaxSlideSeconds = 0.28f;

    private const float StatusThrowIntervalSeconds = 0.46f;

    private const float StickyThrowIntervalSeconds = 0.34f;

    private const float ClumpThrowIntervalSeconds = 0.52f;

    private const float PastAimSeconds = 0.5f;

    private const float TwigStatusIntervalSeconds = 0.7f;

    private const float PokeyIntervalSeconds = 0.75f;

    private const float PokeySpeedPxPerSec = 460f;

    private const float PokeyPairSpreadPx = 16f;

    private const int TwigStatusThrowCount = 3;

    internal static Task RunAsync(MonsterModel enemy, int damagePerBullet)
    {
        _ = damagePerBullet;
        return RunStatusAsync(enemy, throwCount: 2, StatusThrowIntervalSeconds);
    }

    internal static Task RunStickyAsync(MonsterModel enemy, int damagePerBullet)
    {
        _ = damagePerBullet;
        return RunStatusAsync(enemy, throwCount: 2, StickyThrowIntervalSeconds);
    }

    internal static Task RunTwigStickyAsync(MonsterModel enemy, int damagePerBullet)
    {
        _ = damagePerBullet;
        return RunStatusAsync(enemy, TwigStatusThrowCount, TwigStatusIntervalSeconds, aimPast: true);
    }

    internal static Task RunClumpAsync(MonsterModel enemy, int damagePerBullet) =>
        RunClumpShotsAsync(enemy, Math.Max(1, damagePerBullet), throwCount: 2, ClumpThrowIntervalSeconds);

    internal static Task RunPokeyAsync(MonsterModel enemy, int damagePerBullet) =>
        RunPokeyShotsAsync(enemy, Math.Max(1, damagePerBullet));

    private static async Task RunStatusAsync(
        MonsterModel enemy,
        int throwCount,
        float intervalSeconds,
        bool aimPast = false)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        field.ConfigureBounds(bounds);
        field.BeginSimulation(enemy, arena.LocalSoul);

        try
        {
            await PlayCastAsync(enemy, field);
            if (!IsFieldActive(field))
                return;

            for (var i = 0; i < throwCount; i++)
            {
                if (!IsFieldActive(field) || enemy.Creature.IsDead)
                    break;

                if (aimPast)
                    ThrowPastStatus(arena, field, bounds, enemy);
                else
                    ThrowStatus(arena, field, bounds, enemy);
                if (i + 1 < throwCount)
                {
                    PlayThrowSfx(enemy);
                    _ = CreatureCmd.TriggerAnim(enemy.Creature, "Attack", 0.15f);
                    await WaitSecondsOrDeadAsync(intervalSeconds, field, enemy);
                }
            }

            await DrainOwnAsync(field, enemy, EstimateDrainSeconds(throwCount, intervalSeconds, isClump: false));
        }
        finally
        {
            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    private static async Task RunClumpShotsAsync(
        MonsterModel enemy,
        int damage,
        int throwCount,
        float intervalSeconds,
        bool useTwigVisual = false)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        field.ConfigureBounds(bounds);
        field.BeginSimulation(enemy, arena.LocalSoul);

        try
        {
            await PlayCastAsync(enemy, field);
            if (!IsFieldActive(field))
                return;

            for (var i = 0; i < throwCount; i++)
            {
                if (!IsFieldActive(field) || enemy.Creature.IsDead)
                    break;

                ThrowClump(arena, field, bounds, enemy, damage, useTwigVisual);
                if (i + 1 < throwCount)
                {
                    PlayThrowSfx(enemy);
                    _ = CreatureCmd.TriggerAnim(enemy.Creature, "Attack", 0.15f);
                    await WaitSecondsOrDeadAsync(intervalSeconds, field, enemy);
                }
            }

            await DrainOwnAsync(field, enemy, EstimateDrainSeconds(throwCount, intervalSeconds, isClump: true));
        }
        finally
        {
            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    private static async Task RunPokeyShotsAsync(MonsterModel enemy, int damage)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        field.ConfigureBounds(bounds);
        field.BeginSimulation(enemy, arena.LocalSoul);

        try
        {
            await PlayCastAsync(enemy, field);
            if (!IsFieldActive(field))
                return;

            for (var i = 0; i < 2; i++)
            {
                if (!IsFieldActive(field) || enemy.Creature.IsDead)
                    break;

                ThrowPokeyPair(arena, field, bounds, enemy, damage);
                if (i == 0)
                {
                    PlayThrowSfx(enemy);
                    _ = CreatureCmd.TriggerAnim(enemy.Creature, "Attack", 0.15f);
                    await WaitSecondsOrDeadAsync(PokeyIntervalSeconds, field, enemy);
                }
            }

            await DrainOwnAsync(field, enemy, EstimateDrainSeconds(2, PokeyIntervalSeconds, isClump: true, fast: true));
        }
        finally
        {
            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    private static async Task PlayCastAsync(MonsterModel enemy, DanmakuBulletField field)
    {
        if (!enemy.Creature.IsDead)
        {
            PlayThrowSfx(enemy);
            _ = CreatureCmd.TriggerAnim(enemy.Creature, "Cast", 0.5f);
        }

        await WaitSecondsOrDeadAsync(CastWindupSeconds, field, enemy);
    }

    private static void PlayThrowSfx(MonsterModel enemy)
    {
        var entry = enemy.Id.Entry.ToLowerInvariant();
        SfxCmd.Play($"event:/sfx/enemy/enemy_attacks/{entry}/{entry}_attack");
    }

    private static void ThrowStatus(DanmakuArena arena, DanmakuBulletField field, Rect2 bounds, MonsterModel enemy)
    {
        var start = ResolveStartCenter(enemy, bounds);
        var (land, aimNetId) = PickStatusAim(arena, bounds, enemy);
        var flight = Mathf.Clamp(start.DistanceTo(land) / ThrowSpeedPxPerSec, MinFlightSeconds, MaxFlightSeconds);
        var frame = enemy.Rng.NextInt(0, DanmakuSlimeGoopBullet.SheetFrames);
        field.Spawn(
            DanmakuSlimeGoopBullet.CreateStatusCarrier(start, land, flight, frame, aimNetId),
            enemy);
    }

    private static void ThrowPastStatus(DanmakuArena arena, DanmakuBulletField field, Rect2 bounds, MonsterModel enemy)
    {
        var start = ResolveStartCenter(enemy, bounds);
        var (land, aimNetId) = PickPastAim(arena, bounds, enemy);
        var (slideEnd, slideSeconds, flight) = PlanLanding(bounds, start, land, enemy);
        var frame = enemy.Rng.NextInt(0, DanmakuSlimeGoopBullet.SheetFrames);
        field.Spawn(
            DanmakuSlimeGoopBullet.CreateStatusLob(start, land, slideEnd, flight, slideSeconds, frame, aimNetId),
            enemy);
    }

    private static void ThrowPokeyPair(
        DanmakuArena arena,
        DanmakuBulletField field,
        Rect2 bounds,
        MonsterModel enemy,
        int damage)
    {
        var mouth = ResolveStartCenter(enemy, bounds);
        var toBox = bounds.GetCenter() - mouth;
        var perp = toBox.LengthSquared() > 16f
            ? new Vector2(-toBox.Y, toBox.X).Normalized()
            : Vector2.Up;
        for (var n = 0; n < 2; n++)
        {
            var (land, aimNetId) = PickPastAim(arena, bounds, enemy);
            var start = mouth + perp * (n == 0 ? -PokeyPairSpreadPx : PokeyPairSpreadPx);
            var (slideEnd, slideSeconds, flight) = PlanLanding(
                bounds,
                start,
                land,
                enemy,
                PokeySpeedPxPerSec,
                minFlight: 0.16f,
                maxFlight: 0.4f);
            field.Spawn(
                DanmakuSlimeGoopBullet.CreateClump(
                    start,
                    land,
                    slideEnd,
                    flight,
                    slideSeconds,
                    damage,
                    useTwigVisual: false,
                    farSplitArmed: true,
                    aimNetId),
                enemy);
        }
    }

    private static void ThrowClump(
        DanmakuArena arena,
        DanmakuBulletField field,
        Rect2 bounds,
        MonsterModel enemy,
        int damage,
        bool useTwigVisual = false)
    {
        var start = ResolveStartCenter(enemy, bounds);
        var land = SnapshotSoulField(arena, enemy) ?? PickMidBoxPoint(bounds, enemy);
        land = ClampInside(bounds, land, new Vector2(24f, 24f));
        var (slideEnd, slideSeconds, flight) = PlanLanding(bounds, start, land, enemy);
        field.Spawn(
            DanmakuSlimeGoopBullet.CreateClump(
                start,
                land,
                slideEnd,
                flight,
                slideSeconds,
                damage,
                useTwigVisual),
            enemy);
    }

    private static (Vector2 SlideEnd, float SlideSeconds, float Flight) PlanLanding(
        Rect2 bounds,
        Vector2 start,
        Vector2 land,
        MonsterModel enemy,
        float speedPxPerSec = ThrowSpeedPxPerSec,
        float minFlight = MinFlightSeconds,
        float maxFlight = MaxFlightSeconds)
    {
        var flight = Mathf.Clamp(start.DistanceTo(land) / speedPxPerSec, minFlight, maxFlight);
        var travel = land - start;
        var dir = travel.LengthSquared() > 16f
            ? travel.Normalized()
            : Vector2.FromAngle(enemy.Rng.NextFloat() * Mathf.Tau);
        var perp = new Vector2(-dir.Y, dir.X) * (enemy.Rng.NextFloat() * 2f - 1f) * 8f;
        var slidePx = Mathf.Lerp(MinSlidePx, MaxSlidePx, enemy.Rng.NextFloat());
        var half = new Vector2(22f, 22f);
        var slideEnd = ClampInside(bounds, land + dir * slidePx + perp, half);
        var slideSeconds = Mathf.Clamp(land.DistanceTo(slideEnd) / SlideSpeedPxPerSec, MinSlideSeconds, MaxSlideSeconds);
        return (slideEnd, slideSeconds, flight);
    }

    private static Vector2 ResolveStartCenter(MonsterModel enemy, Rect2 bounds)
    {
        if (enemy is not TwigSlimeM)
        {
            var fromMonster = DanmakuMonsterAnchor.TryGetSpitMouthFieldLocal(enemy);
            if (fromMonster != null)
                return fromMonster.Value;
        }

        var visual = NCombatRoom.Instance?.GetCreatureNode(enemy.Creature)?.Visuals;
        if (DanmakuSlimeTackleBullet.TryGetBodyCenterFieldPoint(visual, out var center))
            return center;

        return new Vector2(bounds.End.X + 24f, bounds.GetCenter().Y);
    }

    private static Vector2 PickMidBoxPoint(Rect2 bounds, MonsterModel enemy)
    {
        var center = bounds.GetCenter();
        const float minFromCenter = 52f;
        for (var i = 0; i < 8; i++)
        {
            var x = Mathf.Lerp(bounds.Position.X + bounds.Size.X * 0.28f, bounds.End.X - bounds.Size.X * 0.28f, enemy.Rng.NextFloat());
            var y = Mathf.Lerp(bounds.Position.Y + bounds.Size.Y * 0.32f, bounds.End.Y - bounds.Size.Y * 0.32f, enemy.Rng.NextFloat());
            var point = new Vector2(x, y);
            if (point.DistanceTo(center) >= minFromCenter)
                return point;
        }

        var side = enemy.Rng.NextFloat() < 0.5f ? -1f : 1f;
        return new Vector2(
            Mathf.Clamp(center.X + side * minFromCenter, bounds.Position.X + 28f, bounds.End.X - 28f),
            center.Y);
    }

    private static (Vector2 Land, ulong? AimNetId) PickStatusAim(DanmakuArena arena, Rect2 bounds, MonsterModel enemy)
    {
        var soul = PickParticipatingSoul(arena, enemy);
        if (soul != null)
        {
            var pos = DanmakuCoordBridge.TryGlobalToBulletField(soul.GetGlobalHitboxCenter());
            if (pos != null)
                return (ClampInside(bounds, pos.Value, new Vector2(24f, 24f)), soul.BoundPlayerNetId);
        }

        return (PickMidBoxPoint(bounds, enemy), null);
    }

    private static (Vector2 Land, ulong? AimNetId) PickPastAim(DanmakuArena arena, Rect2 bounds, MonsterModel enemy)
    {
        var soul = PickParticipatingSoul(arena, enemy);
        if (soul != null)
        {
            var past = soul.GetTrailSampleCenterAgo(PastAimSeconds);
            return (ClampInside(bounds, past, new Vector2(24f, 24f)), soul.BoundPlayerNetId);
        }

        return (PickMidBoxPoint(bounds, enemy), null);
    }

    private static Vector2? SnapshotSoulField(DanmakuArena arena, MonsterModel enemy)
    {
        var soul = PickParticipatingSoul(arena, enemy);
        if (soul == null)
            return null;

        return DanmakuCoordBridge.TryGlobalToBulletField(soul.GetGlobalHitboxCenter());
    }

    private static DanmakuSoul? PickParticipatingSoul(DanmakuArena arena, MonsterModel enemy)
    {
        var candidates = new List<DanmakuSoul>();
        foreach (var soul in arena.Souls)
        {
            if (!soul.ParticipatesInDanmaku || !GodotObject.IsInstanceValid(soul.Node))
                continue;
            candidates.Add(soul);
        }

        if (candidates.Count == 0)
            return null;

        return candidates[enemy.Rng.NextInt(0, candidates.Count)];
    }

    private static Vector2 ClampInside(Rect2 bounds, Vector2 point, Vector2 pad)
    {
        return new Vector2(
            Mathf.Clamp(point.X, bounds.Position.X + pad.X, bounds.End.X - pad.X),
            Mathf.Clamp(point.Y, bounds.Position.Y + pad.Y, bounds.End.Y - pad.Y));
    }

    private static float EstimateDrainSeconds(int throwCount, float intervalSeconds, bool isClump, bool fast = false)
    {
        var rest = isClump ? DanmakuSlimeGoopBullet.ClumpRestSeconds : DanmakuSlimeGoopBullet.StatusRestSeconds;
        var slide = isClump ? MaxSlideSeconds : DanmakuSlimeGoopBullet.MaxSplitSlideSeconds;
        var flight = fast ? 0.4f : isClump ? MaxFlightSeconds : DanmakuSlimeGoopBullet.SplitFallbackSeconds;
        return CastWindupSeconds
            + Mathf.Max(0, throwCount - 1) * intervalSeconds
            + flight
            + slide
            + rest
            + 0.45f;
    }

    private static async Task DrainOwnAsync(DanmakuBulletField field, MonsterModel enemy, float timeoutSeconds)
    {
        var startMsec = Time.GetTicksMsec();
        while (IsFieldActive(field)
               && (Time.GetTicksMsec() - startMsec) / 1000f < timeoutSeconds
               && field.AnyUnconsumed(IsOwnGoop))
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field))
                return;

            _ = await DanmakuFrameWait.NextClampedDeltaAsync();
        }

        bool IsOwnGoop(DanmakuBullet bullet) =>
            bullet.TypeId == DanmakuSlimeGoopBullet.TypeId
            && ReferenceEquals(bullet.DamageSource, enemy);
    }

    private static async Task WaitSecondsOrDeadAsync(float seconds, DanmakuBulletField field, MonsterModel enemy)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
        }
    }

    private static bool IsFieldActive(DanmakuBulletField field) =>
        DanmakuArenaHost.Arena?.BulletField == field;
}
