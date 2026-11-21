using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=49</c> <c>d=0</c> 紧绕藤蔓。六根藤从框的各边依次探出，瞄灵魂刚才运动的稍前一点。
/// 挂上原版缠结（攻击牌 +1 费，并走现有的缠身 TP 扣费），不另写一套 TP 规则。
/// </summary>
internal static class DanmakuVineShamblerGraspingVinesPattern
{
    internal const int PatternId = 49;

    internal const decimal TangledAmount = 1m;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet);

    private static async Task RunCoreAsync(MonsterModel enemy, int damagePerBullet)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        field.BeginSimulation(enemy, arena.LocalSoul);

        try
        {
            if (!enemy.Creature.IsDead)
            {
                var entry = enemy.Id.Entry.ToLowerInvariant();
                SfxCmd.Play($"event:/sfx/enemy/enemy_attacks/{entry}/{entry}_attack");
                _ = CreatureCmd.TriggerAnim(
                    enemy.Creature,
                    DanmakuVineShamblerGraspingVinesConstants.AttackAnim,
                    0.25f);
            }

            await EnsureTangledAsync(enemy);

            var slots = BuildSlots();
            for (var i = 0; i < slots.Length; i++)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!IsFieldActive(field) || enemy.Creature.IsDead)
                    break;

                var aim = ResolveAim(bounds);
                DanmakuCombatSounds.PlayAlert();
                field.SpawnAt(
                    DanmakuVineShamblerGraspingVinesBullet.Create(
                        bounds,
                        slots[i].Side,
                        slots[i].Along,
                        aim,
                        Math.Max(0, damagePerBullet)),
                    enemy, "vine-shambler.grasp.slot", (uint)i);

                if (i + 1 < slots.Length)
                    await WaitSecondsAsync(field, DanmakuVineShamblerGraspingVinesConstants.StaggerSeconds);
            }

            await DrainAsync(field);
        }
        finally
        {
            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    private static async Task EnsureTangledAsync(MonsterModel enemy)
    {
        if (enemy.Creature.IsDead)
            return;

        var players = CombatManager.Instance?.DebugOnlyGetState()?.Players;
        if (players == null)
            return;

        var choice = new ThrowingPlayerChoiceContext();
        foreach (var player in players)
        {
            if (player.Creature is not { IsDead: false } target)
                continue;

            await PowerCmd.Apply<TangledPower>(
                choice,
                target,
                TangledAmount,
                enemy.Creature,
                null);
        }
    }

    private static DanmakuVineSpawnSlot[] BuildSlots()
    {
        var source = DanmakuVineShamblerGraspingVinesConstants.Slots;
        var slots = new DanmakuVineSpawnSlot[source.Length];
        Array.Copy(source, slots, source.Length);
        var rng = DanmakuPatternRandom.Create("vine-shambler.grasp.slots");
        for (var i = slots.Length - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (slots[i], slots[j]) = (slots[j], slots[i]);
        }

        for (var i = 1; i < slots.Length; i++)
        {
            if (slots[i].Side != slots[i - 1].Side)
                continue;

            for (var j = i + 1; j < slots.Length; j++)
            {
                if (slots[j].Side == slots[i - 1].Side)
                    continue;

                (slots[i], slots[j]) = (slots[j], slots[i]);
                break;
            }
        }

        return slots;
    }

    private static Vector2 ResolveAim(Rect2 bounds)
    {
        var soul = DanmakuArenaHost.Arena?.LocalSoul;
        if (soul == null || !GodotObject.IsInstanceValid(soul.Node))
            return bounds.GetCenter();

        var now = soul.GetTrailSampleCenter();
        var ahead = soul.GetTrailSampleCenterAhead(DanmakuVineShamblerGraspingVinesConstants.AimLeadSeconds);
        var delta = ahead - now;
        var max = DanmakuVineShamblerGraspingVinesConstants.MaxLeadPx;
        if (delta.LengthSquared() > max * max && delta.LengthSquared() > 0.01f)
            ahead = now + delta.Normalized() * max;

        var margin = DanmakuVineShamblerGraspingVinesConstants.AimMarginPx;
        return new Vector2(
            Mathf.Clamp(ahead.X, bounds.Position.X + margin, bounds.End.X - margin),
            Mathf.Clamp(ahead.Y, bounds.Position.Y + margin, bounds.End.Y - margin));
    }

    private static async Task DrainAsync(DanmakuBulletField field)
    {
        var elapsed = 0f;
        while (elapsed < DanmakuVineShamblerGraspingVinesConstants.DrainTimeoutSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field))
                return;

            if (!field.AnyUnconsumed(static bullet => bullet.TypeId == DanmakuVineShamblerGraspingVinesBullet.TypeId))
                return;

            elapsed += await DanmakuFrameWait.NextDeltaAsync();
        }
    }

    /// <summary>大啃咀嚼时借一根藤。不挂缠结，瞄准和子弹仍走紧绕藤蔓。</summary>
    internal static void SpawnAimed(
        DanmakuBulletField field,
        MonsterModel enemy,
        DanmakuVineSide side,
        float along,
        int damage,
        Vector2[]? polygon = null)
    {
        if (!IsFieldActive(field) || enemy.Creature.IsDead)
            return;

        var bounds = DanmakuArenaHost.Arena?.BulletCoordinateBounds ?? field.PlayableBounds;
        var aim = ResolveAim(bounds);
        var damageClamped = Math.Max(0, damage);
        DanmakuCombatSounds.PlayAlert();
        var bullet = polygon is { Length: >= 3 }
            ? DanmakuVineShamblerGraspingVinesBullet.CreateOnPolygon(polygon, bounds, side, along, aim, damageClamped)
            : DanmakuVineShamblerGraspingVinesBullet.Create(bounds, side, along, aim, damageClamped);
        field.Spawn(bullet, enemy, "vine-shambler.grasp.assigned");
    }

    /// <summary>预瞄、伸出、停留都结束才返回，不等碎片落地。伤害仍只在伸出和停留。</summary>
    internal static Task WaitWhileHotAsync(DanmakuBulletField field, float maxSeconds) =>
        WaitWhileHotAsync(field, maxSeconds, null);

    internal static async Task WaitWhileHotAsync(DanmakuBulletField field, float maxSeconds, Action<float>? onFrame)
    {
        var elapsed = 0f;
        while (elapsed < maxSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field))
                return;

            var playing = false;
            field.ForEachUnconsumed(bullet =>
            {
                if (bullet.TypeId == DanmakuVineShamblerGraspingVinesBullet.TypeId
                    && DanmakuVineShamblerGraspingVinesBullet.IsPlaying(bullet))
                    playing = true;
            });
            if (!playing)
                return;

            var dt = await DanmakuFrameWait.NextDeltaAsync();
            onFrame?.Invoke(dt);
            elapsed += dt;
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

    private static bool IsFieldActive(DanmakuBulletField field)
    {
        if (DanmakuArenaHost.Arena?.BulletField != field)
            return false;

        var node = field.Node;
        return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
    }
}
