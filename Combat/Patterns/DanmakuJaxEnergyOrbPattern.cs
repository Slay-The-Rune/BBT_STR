using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=47</c> 能量球：内切圆公转。
/// <c>d=0</c> 左侧顺时针一颗；<c>d≥1</c> 左顺 / 右逆对向两颗。
/// </summary>
internal static class DanmakuJaxEnergyOrbPattern
{
    internal const int PatternId = 47;

    internal const float DurationSeconds = 6f;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, dual: false);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, dual: true);

    private static async Task RunCoreAsync(MonsterModel enemy, int damagePerBullet, bool dual)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        field.ConfigureBounds(bounds);
        field.BeginSimulation(enemy, arena.LocalSoul);

        var spawned = new List<DanmakuBullet>(2);
        try
        {
            Track(spawned, field.SpawnAt(
                DanmakuJaxEnergyBallBullet.Create(
                    bounds,
                    DanmakuJaxEnergyBallBullet.StartLeftRadians,
                    clockwise: true,
                    damagePerBullet),
                enemy, "jax.orb", 0));

            if (dual)
            {
                Track(spawned, field.SpawnAt(
                    DanmakuJaxEnergyBallBullet.Create(
                        bounds,
                        DanmakuJaxEnergyBallBullet.StartRightRadians,
                        clockwise: false,
                        damagePerBullet),
                    enemy, "jax.orb", 1));
            }

            var elapsed = 0f;
            while (elapsed < DurationSeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();

                if (!IsFieldActive(field) || enemy.Creature.IsDead)
                    return;

                if (OwnerIsHanging(enemy))
                {
                    foreach (var bullet in spawned)
                        bullet.Consumed = true;
                    return;
                }

                elapsed += await DanmakuFrameWait.NextDeltaAsync();
            }
        }
        finally
        {
            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    private static void Track(List<DanmakuBullet> spawned, DanmakuBullet? bullet)
    {
        if (bullet != null)
            spawned.Add(bullet);
    }

    /// <summary>被甩动吊起来之后，公转那几颗让位给尾钩上的直线光球。</summary>
    private static bool OwnerIsHanging(MonsterModel enemy)
    {
        var visuals = NCombatRoom.Instance?.GetCreatureNode(enemy.Creature)?.Visuals;
        return DanmakuSlitheringStranglerLashPattern.DanmakuPartnerVisuals.IsRidden(visuals);
    }

    private static bool IsFieldActive(DanmakuBulletField field)
    {
        if (DanmakuArenaHost.Arena?.BulletField != field)
            return false;

        var node = field.Node;
        return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
    }
}
