using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// 史莱姆吐黏液，每一口都放「黏糊射击」（Cast）动画，在原版子弹出现的那一帧从同一根骨骼吐出 <c>slime.png</c>，原版那颗藏掉。
/// <c>id=16</c> 叶小黏液 2 口、<c>id=17</c> 叶中黏糊射击 2 口：飞近灵魂裂成 3 小滩。
/// <c>id=18</c> 叶中团块 2 口：招式伤害，砸地震屏。<c>id=19</c> 枝中黏糊射击 3 口。
/// 中史莱姆有小史莱姆在冲撞时先去叠塔当底座，边走边吐；没人叠就站在框外吐。
/// </summary>
internal static class DanmakuSlimeGoopPattern
{
    internal const int PatternId = 16;

    internal const int StickyPatternId = 17;

    internal const int ClumpPatternId = 18;

    internal const int TwigStickyPatternId = 19;

    /// <summary>中史莱姆身上原版子弹槽；叶小两滴口水槽。</summary>
    private static readonly string[] MediumProjectileSlots = ["projectile"];

    private static readonly string[] SmallProjectileSlots = ["projectile_small", "projectile_small2"];

    /// <summary>Spine 事件不来时，按 fire 时刻再多等这么久就自己吐。</summary>
    private const float FireFallbackSlackSeconds = 0.22f;

    private const float AimPadPx = 22f;

    /// <summary>叠塔里第一口前先让塔走两步。</summary>
    private const float TowerFirstSpitSeconds = 0.9f;

    private const float TowerTailSeconds = 0.9f;

    private readonly record struct SpitPlan(
        int Count,
        float IntervalSeconds,
        DanmakuSlimeGoopKind Kind,
        bool Split,
        float FireAtSeconds,
        string MouthBone,
        float SpeedPxPerSec,
        float MinFlightSeconds,
        float MaxFlightSeconds,
        float Gravity,
        float Scale,
        float Lead,
        float RestSeconds);

    private static readonly SpitPlan LeafSmallPlan = new(
        Count: 2,
        IntervalSeconds: 0.7f,
        DanmakuSlimeGoopKind.Status,
        Split: true,
        FireAtSeconds: 0.333f,
        MouthBone: "lips_base",
        SpeedPxPerSec: 200f,
        MinFlightSeconds: 0.75f,
        MaxFlightSeconds: 1.55f,
        Gravity: 700f,
        Scale: 0.5f,
        Lead: 0.18f,
        DanmakuSlimeGoopBullet.StatusRestSeconds);

    private static readonly SpitPlan LeafStickyPlan = LeafSmallPlan with
    {
        IntervalSeconds = 0.85f,
        FireAtSeconds = 0.733f,
        MouthBone = "spitwad",
        Scale = 0.78f,
    };

    private static readonly SpitPlan LeafClumpPlan = LeafStickyPlan with
    {
        Kind = DanmakuSlimeGoopKind.Clump,
        Split = false,
        IntervalSeconds = 0.9f,
        SpeedPxPerSec = 250f,
        MinFlightSeconds = 0.62f,
        MaxFlightSeconds = 1.25f,
        Gravity = 900f,
        Scale = 1f,
        Lead = 0.22f,
        RestSeconds = DanmakuSlimeGoopBullet.ClumpRestSeconds,
    };

    private static readonly SpitPlan TwigStickyPlan = LeafStickyPlan with
    {
        Count = 3,
        Split = false,
        IntervalSeconds = 0.62f,
        FireAtSeconds = 0.4f,
        Scale = 0.72f,
    };

    internal static Task RunAsync(MonsterModel enemy, int damagePerBullet) =>
        RunPlanAsync(enemy, LeafSmallPlan, damagePerBullet);

    internal static Task RunStickyAsync(MonsterModel enemy, int damagePerBullet) =>
        RunPlanAsync(enemy, LeafStickyPlan, damagePerBullet);

    internal static Task RunClumpAsync(MonsterModel enemy, int damagePerBullet) =>
        RunPlanAsync(enemy, LeafClumpPlan, damagePerBullet);

    internal static Task RunTwigStickyAsync(MonsterModel enemy, int damagePerBullet) =>
        RunPlanAsync(enemy, TwigStickyPlan, damagePerBullet);

    private static async Task RunPlanAsync(MonsterModel enemy, SpitPlan plan, int damage)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        field.ConfigureBounds(bounds);
        field.BeginSimulation(enemy, arena.LocalSoul);

        var spine = DanmakuSlimeSpine.TryCreate(enemy.Creature);
        var slots = enemy is LeafSlimeM or TwigSlimeM ? MediumProjectileSlots : SmallProjectileSlots;
        var handedOff = false;
        try
        {
            if (spine != null)
            {
                foreach (var slot in slots)
                    spine.HideSlot(slot);
                spine.HookEvents();
            }

            var towered = enemy is LeafSlimeM or TwigSlimeM
                && await DanmakuSlimeTacklePattern.TryRunMediumInTowerAsync(
                    enemy,
                    window => SpitLoopAsync(arena, field, bounds, enemy, spine, plan, damage, window));
            if (!towered)
                await SpitWhileStranglerAttacksAsync(arena, field, bounds, enemy, spine, plan, damage);

            handedOff = HandOffGoop(field, enemy, plan.MaxFlightSeconds + plan.RestSeconds + 1.2f);
        }
        finally
        {
            if (spine != null)
            {
                foreach (var slot in slots)
                    spine.ShowSlot(slot);
                spine.Dispose();
            }

            if (!handedOff && IsFieldActive(field))
                field.EndSimulation();
        }
    }

    /// <summary>
    /// 先打完这一轮。和蛇行扼杀者同场时，它的攻击还没结束就再打一轮，直到它结束。
    /// 单独遇到史莱姆时扼杀者不在，打完一轮就停。
    /// </summary>
    private static async Task SpitWhileStranglerAttacksAsync(
        DanmakuArena arena,
        DanmakuBulletField field,
        Rect2 bounds,
        MonsterModel enemy,
        DanmakuSlimeSpine? spine,
        SpitPlan plan,
        int damage)
    {
        while (true)
        {
            await SpitLoopAsync(arena, field, bounds, enemy, spine, plan, damage, towerWindowSeconds: null);
            if (enemy is not (LeafSlimeM or TwigSlimeM)
                || !DanmakuSlitheringStrangler.IsAttacking
                || !IsFieldActive(field)
                || enemy.Creature.IsDead)
                return;

            await WaitSecondsOrDeadAsync(plan.IntervalSeconds, field, enemy);
            if (!DanmakuSlitheringStrangler.IsAttacking || !IsFieldActive(field) || enemy.Creature.IsDead)
                return;
        }
    }

    /// <summary>
    /// 一口一口吐。单独站着时按固定间隔；在叠塔里把几口均匀摊到塔的时长里，像防空炮一样隔一阵冲天上来一发。
    /// </summary>
    private static async Task SpitLoopAsync(
        DanmakuArena arena,
        DanmakuBulletField field,
        Rect2 bounds,
        MonsterModel enemy,
        DanmakuSlimeSpine? spine,
        SpitPlan plan,
        int damage,
        float? towerWindowSeconds)
    {
        var interval = plan.IntervalSeconds;
        if (towerWindowSeconds is { } window)
        {
            await WaitSecondsOrDeadAsync(TowerFirstSpitSeconds, field, enemy);
            var usable = Mathf.Max(0f, window - TowerFirstSpitSeconds - TowerTailSeconds);
            interval = Mathf.Max(plan.IntervalSeconds, usable / Mathf.Max(1, plan.Count));
        }

        for (var i = 0; i < plan.Count; i++)
        {
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            var castSeconds = await CastAndFireAsync(arena, field, bounds, enemy, spine, plan, damage);
            if (i + 1 < plan.Count)
                await WaitSecondsOrDeadAsync(Mathf.Max(0.12f, interval - castSeconds), field, enemy);
        }
    }

    /// <summary>放一次 Cast，等到原版子弹该出现的那一帧把我们的弹吐出去。返回从抬手到吐出用了多久。</summary>
    private static async Task<float> CastAndFireAsync(
        DanmakuArena arena,
        DanmakuBulletField field,
        Rect2 bounds,
        MonsterModel enemy,
        DanmakuSlimeSpine? spine,
        SpitPlan plan,
        int damage)
    {
        var fired = false;
        void OnEvent(string name)
        {
            if (name == "fire")
                fired = true;
        }

        if (spine != null)
            spine.AnimationEvent += OnEvent;

        var elapsed = 0f;
        try
        {
            PlayThrowSfx(enemy);
            _ = CreatureCmd.TriggerAnim(enemy.Creature, "Cast", 0f);
            while (!fired)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!IsFieldActive(field) || enemy.Creature.IsDead)
                    return elapsed;

                elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
                if (spine != null
                    && spine.CurrentAnimationName() is { } anim
                    && anim.Contains("cast", StringComparison.OrdinalIgnoreCase)
                    && spine.TrackTime() >= plan.FireAtSeconds)
                    fired = true;
                if (elapsed >= plan.FireAtSeconds + FireFallbackSlackSeconds)
                    fired = true;
            }
        }
        finally
        {
            if (spine != null)
                spine.AnimationEvent -= OnEvent;
        }

        Fire(arena, field, bounds, enemy, spine, plan, damage);
        return elapsed;
    }

    private static void Fire(
        DanmakuArena arena,
        DanmakuBulletField field,
        Rect2 bounds,
        MonsterModel enemy,
        DanmakuSlimeSpine? spine,
        SpitPlan plan,
        int damage)
    {
        var start = ResolveMouth(enemy, spine, plan, bounds);
        var soul = DanmakuSlimeAim.PickSoul(arena, enemy);
        var target = soul != null
            ? DanmakuSlimeAim.Intercept(
                start,
                soul,
                d => DanmakuSlimeGoopBullet.FlightSecondsFor(d, plan.SpeedPxPerSec, plan.MinFlightSeconds, plan.MaxFlightSeconds),
                plan.Lead,
                bounds,
                AimPadPx,
                DanmakuSlimeAim.BulletLeadCapPx)
            : PickMidBoxPoint(bounds, enemy);
        var flight = DanmakuSlimeGoopBullet.FlightSecondsFor(
            start.DistanceTo(target),
            plan.SpeedPxPerSec,
            plan.MinFlightSeconds,
            plan.MaxFlightSeconds);
        field.Spawn(
            DanmakuSlimeGoopBullet.Create(new DanmakuSlimeShot(
                start,
                target,
                flight,
                plan.Gravity,
                plan.Scale,
                plan.Kind,
                damage,
                plan.Split,
                soul?.BoundPlayerNetId,
                plan.RestSeconds)),
            enemy, "slime.goop.clump");
    }

    /// <summary>原版子弹那根骨骼；读不到就用身体判定框靠灵魂一侧的上沿。</summary>
    private static Vector2 ResolveMouth(MonsterModel enemy, DanmakuSlimeSpine? spine, SpitPlan plan, Rect2 bounds)
    {
        if (spine != null && spine.TryBoneField(plan.MouthBone, out var bone))
            return bone;

        var visuals = NCombatRoom.Instance?.GetCreatureNode(enemy.Creature)?.Visuals;
        if (DanmakuSlimeTackleBullet.TryGetBodyFieldRect(visuals, out var body))
        {
            var towardBox = bounds.GetCenter().X < body.GetCenter().X ? -1f : 1f;
            return new Vector2(body.GetCenter().X + towardBox * body.Size.X * 0.3f, body.Position.Y + body.Size.Y * 0.25f);
        }

        return new Vector2(bounds.End.X + 24f, bounds.GetCenter().Y);
    }

    private static Vector2 PickMidBoxPoint(Rect2 bounds, MonsterModel enemy)
    {
        var x = Mathf.Lerp(bounds.Position.X + bounds.Size.X * 0.25f, bounds.End.X - bounds.Size.X * 0.25f, enemy.Rng.NextFloat());
        var y = Mathf.Lerp(bounds.Position.Y + bounds.Size.Y * 0.3f, bounds.End.Y - bounds.Size.Y * 0.3f, enemy.Rng.NextFloat());
        return new Vector2(x, y);
    }

    private static void PlayThrowSfx(MonsterModel enemy)
    {
        var entry = enemy.Id.Entry.ToLowerInvariant();
        SfxCmd.Play($"event:/sfx/enemy/enemy_attacks/{entry}/{entry}_attack");
    }

    /// <summary>
    /// 吐完就把招式交回去。还在飞、还摊在地上的弹继续留在框里，不挡下一个敌人。
    /// 发下一手牌之前会先等框离场。
    /// 叶小、叶中、枝中的黏液和团块都走这里。
    /// </summary>
    private static bool HandOffGoop(DanmakuBulletField field, MonsterModel enemy, float timeoutSeconds)
    {
        if (!IsFieldActive(field) || !field.AnyUnconsumed(bullet => OwnsGoop(enemy, bullet)))
            return false;

        if (DanmakuPhase.TryRetainArena() is not { } lease)
            return false;

        _ = TaskHelper.RunSafely(LingerThenReleaseAsync(field, enemy, timeoutSeconds, lease));
        return true;
    }

    private static async Task LingerThenReleaseAsync(
        DanmakuBulletField field, MonsterModel enemy, float timeoutSeconds, DanmakuPhase.ArenaLease lease)
    {
        try
        {
            await DrainOwnAsync(field, enemy, timeoutSeconds);
        }
        catch (OperationCanceledException) when (lease.Token.IsCancellationRequested || !lease.IsCurrent)
        {
            // 已注销的阶段由取消路径统一清场。
        }
        finally
        {
            try
            {
                if (lease.IsCurrent && IsFieldActive(field))
                    field.EndSimulation();
            }
            finally
            {
                await lease.ReleaseAsync();
            }
        }
    }

    private static async Task DrainOwnAsync(DanmakuBulletField field, MonsterModel enemy, float timeoutSeconds)
    {
        var elapsed = 0f;
        while (IsFieldActive(field) && elapsed < timeoutSeconds && field.AnyUnconsumed(bullet => OwnsGoop(enemy, bullet)))
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field))
                return;

            elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
        }
    }

    private static bool OwnsGoop(MonsterModel enemy, DanmakuBullet bullet) =>
        bullet.TypeId == DanmakuSlimeGoopBullet.TypeId
        && ReferenceEquals(bullet.DamageSource, enemy);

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
