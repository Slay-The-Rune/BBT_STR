using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=44</c> <c>d=0</c> 缠身。六根红蛇皮麻花从各边追灵魂，瞄稍前一点。
/// 碰到加 2 点紧缠；整段弹幕结束后再照旧挂紧缠 3。两种都是 <c>ConstrictPower</c>。
/// 规格 tip <c>3769a39b741a317559859b104e7100a2eeb189e7</c>。
/// 实测沿用紧绕藤蔓 0.6 秒间隔时叠着两三根，没法躲。这里等上一根抽回后再出下一根。
/// </summary>
internal static class DanmakuSlitheringStranglerConstrictPattern
{
    internal const int PatternId = 44;

    /// <summary>上一根离开伤害段并抽回之后，才出下一根的预瞄。场上同时只有一根在伤人。</summary>
    private const float StaggerSeconds =
        DanmakuVineShamblerGraspingVinesConstants.TelegraphSeconds
        + DanmakuVineShamblerGraspingVinesConstants.GrowSeconds
        + DanmakuVineShamblerGraspingVinesConstants.HoldSeconds
        + DanmakuVineShamblerGraspingVinesConstants.SnapSeconds
        + 0.16f;

    internal static async Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet)
    {
        _ = damagePerBullet;
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
        {
            await DanmakuSlitheringStrangler.ApplyMoveConstrictAsync(enemy);
            return;
        }

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        field.BeginSimulation(enemy, arena.LocalSoul);

        try
        {
            DanmakuSlitheringStrangler.PlayAttack(enemy, "Constrict");
            var slots = ShuffledSlots();
            for (var i = 0; i < slots.Length; i++)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!IsFieldActive(field) || enemy.Creature.IsDead)
                    break;

                var soul = DanmakuSlitheringStrangler.PickChaseSoul();
                var bullet = DanmakuVineShamblerGraspingVinesBullet.Create(
                    bounds,
                    slots[i].Side,
                    slots[i].Along,
                    DanmakuVineShamblerGraspingVinesBullet.LeadAim(bounds, soul),
                    0);
                DanmakuVineShamblerGraspingVinesBullet.ConfigureStrangler(
                    bullet,
                    chase: true,
                    braid: true,
                    DanmakuSlitheringStrangler.ContactConstrict,
                    soul);
                DanmakuCombatSounds.PlayAlert();
                if (field.Spawn(bullet, enemy) == null)
                    break;

                if (i + 1 < slots.Length)
                    await WaitSecondsAsync(field, StaggerSeconds);
            }

            await DrainAsync(field);
        }
        finally
        {
            if (IsFieldActive(field))
                field.EndSimulation();
        }

        await DanmakuSlitheringStrangler.ApplyMoveConstrictAsync(enemy);
    }

    private static DanmakuVineSpawnSlot[] ShuffledSlots()
    {
        var source = DanmakuVineShamblerGraspingVinesConstants.Slots;
        var slots = new DanmakuVineSpawnSlot[source.Length];
        Array.Copy(source, slots, source.Length);
        var rng = Random.Shared;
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

    private static async Task DrainAsync(DanmakuBulletField field)
    {
        var elapsed = 0f;
        while (elapsed < DrainTimeoutSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field))
                return;

            if (!field.AnyUnconsumed(static bullet => bullet.TypeId == DanmakuVineShamblerGraspingVinesBullet.TypeId))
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

    private const float DrainTimeoutSeconds =
        5f * StaggerSeconds
        + DanmakuVineShamblerGraspingVinesConstants.TelegraphSeconds
        + DanmakuVineShamblerGraspingVinesConstants.GrowSeconds
        + DanmakuVineShamblerGraspingVinesConstants.HoldSeconds
        + DanmakuVineShamblerGraspingVinesConstants.SnapSeconds
        + DanmakuVineShamblerGraspingVinesConstants.DebrisSeconds
        + 0.7f;

    private static bool IsFieldActive(DanmakuBulletField field)
    {
        if (DanmakuArenaHost.Arena?.BulletField != field)
            return false;

        var node = field.Node;
        return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
    }
}
