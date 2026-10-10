using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=999</c>：蓝魂跑酷测试 — 超大框、平台 + Celeste 尖刺（可擦弹）、时长极长。
/// 比例：世界一格 = 8 × <see cref="DanmakuBlueSoulGameplay.FeelScale"/>（默认 20px）。
/// </summary>
internal static class DanmakuBlueSoulTestPattern
{
    internal const int PatternId = 999;

    /// <summary>测试用超长时长（秒）。</summary>
    internal const float PatternSeconds = 9999999999f;

    internal static async Task RunAsync(MonsterModel enemy, int damagePerBullet)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        // 覆盖路径通常已在开框前放大；此处再确保（含绑定表直接跑 999 / intro 复用小框等情况）。
        arena.SetOuterSize(arena.ComputeBlueSoulTestOuterSize());

        var field = arena.BulletField;
        field.ConfigureBounds(arena.BulletCoordinateBounds);
        field.BeginSimulation(enemy, arena.LocalSoul);

        var course = DanmakuBlueSoulParkourCourse.TryCreate(arena);
        if (course != null)
        {
            course.RegisterGraze(field);
            PlaceSoulsOnSpawn(arena, course.SpawnNodePosition);
        }
        else
        {
            foreach (var soul in arena.Souls)
            {
                if (GodotObject.IsInstanceValid(soul.Node))
                    soul.ResetToCenter();
            }
        }

        try
        {
            var elapsed = 0f;
            while (elapsed < PatternSeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();

                if (!IsBulletFieldActive(field))
                    return;

                if (course != null)
                    await TickSpikeHitsAsync(arena, course, enemy, damagePerBullet);

                elapsed += await DanmakuFrameWait.NextDeltaAsync();
            }
        }
        finally
        {
            if (course != null)
            {
                course.UnregisterGraze(field);
                course.Dispose();
            }

            if (IsBulletFieldActive(field))
                field.EndSimulation();
        }
    }

    private static void PlaceSoulsOnSpawn(DanmakuArena arena, Vector2 spawnNodePosition)
    {
        foreach (var soul in arena.Souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node))
                continue;

            soul.Node.Position = spawnNodePosition;
        }
    }

    private static async Task TickSpikeHitsAsync(
        DanmakuArena arena,
        DanmakuBlueSoulParkourCourse course,
        MonsterModel enemy,
        int damagePerBullet)
    {
        var soul = arena.LocalSoul;
        if (soul == null || !soul.ParticipatesInDanmaku || !GodotObject.IsInstanceValid(soul.Node))
            return;

        if (soul.BoundPlayerNetId is not ulong netId)
            return;

        var creature = TryGetCreature(netId);
        if (creature == null || creature.IsDead)
            return;

        var soulHitbox = soul.GetHitbox();
        foreach (var spikeHitbox in course.EnumerateDamageHitboxes())
        {
            if (!DanmakuBulletCollision.Intersects(soulHitbox, spikeHitbox))
                continue;

            await DanmakuBulletHit.TryApplyHitAsync(creature, enemy, damagePerBullet);
            return;
        }
    }

    private static Creature? TryGetCreature(ulong playerNetId)
    {
        var combatState = CombatManager.Instance?.DebugOnlyGetState();
        return combatState?.Players.FirstOrDefault(p => p.NetId == playerNetId)?.Creature;
    }

    private static bool IsBulletFieldActive(DanmakuBulletField field)
    {
        if (DanmakuArenaHost.Arena?.BulletField != field)
            return false;

        var node = field.Node;
        return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
    }
}
