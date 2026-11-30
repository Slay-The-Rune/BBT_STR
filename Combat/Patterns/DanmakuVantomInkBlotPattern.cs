using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using MegaCrit.Sts2.Core.Random;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=58</c> 墨迹：大方框内小圆框被触手撞着弹跳；方框内悬停墨点。
/// </summary>
internal static class DanmakuVantomInkBlotPattern
{
    internal const int PatternId = 58;

    private const float AttackImpactWaitSeconds = 0.35f;

    private const float ReactSeconds = 0.9f;

    private const float BounceSeconds = 7.2f;

    private const float SlamSpreadDegrees = 32f;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, InkDotLayout.Lattice);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, InkDotLayout.Concentric);

    internal static Task RunDifficulty2Async(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, InkDotLayout.Orbiting);

    private enum InkDotLayout
    {
        Lattice,
        Concentric,
        Orbiting,
    }

    private static async Task RunCoreAsync(MonsterModel enemy, int damagePerBullet, InkDotLayout layout)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        field.ConfigureBounds(bounds);
        field.BeginSimulation(enemy, arena.LocalSoul);

        DanmakuVantomInkCircleHost? circle = null;
        var split = arena.SplitSouls;
        try
        {
            if (split != null)
            {
                SpawnInkDots(field, enemy, arena.LocalSoul, split.LeftBounds, layout, damagePerBullet);
                SpawnInkDots(field, enemy, arena.LocalSoul?.RightHalf, split.RightBounds, layout, damagePerBullet, rightBox: true);
            }
            else
            {
                circle = new DanmakuVantomInkCircleHost(arena, bounds, DanmakuVantomInkArena.CircleRadiusPx);
                foreach (var soul in arena.Souls)
                {
                    if (GodotObject.IsInstanceValid(soul.Node))
                        soul.ResetToCenter();
                }
                SpawnInkDots(field, enemy, arena.LocalSoul, bounds, layout, damagePerBullet);
            }

            await WaitSecondsBounded(ReactSeconds, field, enemy);
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            if (!enemy.Creature.IsDead)
            {
                SfxCmd.Play("event:/sfx/enemy/enemy_attacks/vantom/vantom_inky_lance");
                await CreatureCmd.TriggerAnim(enemy.Creature, "Attack", AttackImpactWaitSeconds);
            }

            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            PlaySlamImpact();
            if (circle != null)
                circle.ApplySlam(ComputeSlamDirection(circle, arena.LocalSoul));

            var elapsed = 0f;
            while (elapsed < BounceSeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!IsFieldActive(field) || enemy.Creature.IsDead)
                    return;

                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                circle?.Tick(dt);
                elapsed += dt;
            }
        }
        finally
        {
            circle?.Dispose();
            if (split?.DeathPlayback is { } playback)
                await playback;
            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    private static void SpawnInkDots(
        DanmakuBulletField field,
        MonsterModel enemy,
        DanmakuSoul? aimSoul,
        Rect2 bounds,
        InkDotLayout layout,
        int damagePerBullet,
        bool rightBox = false)
    {
        if (layout == InkDotLayout.Orbiting)
        {
            var orbits = DanmakuVantomInkDotBullet.OrbitingRings(bounds);
            for (var i = 0; i < orbits.Count; i++)
                field.SpawnAt(DanmakuVantomInkDotBullet.CreateOrbiting(orbits[i], i, damagePerBullet, aimSoul),
                    enemy, rightBox ? "vantom.ink.right.orbit" : "vantom.ink.orbit", (uint)i);
            return;
        }

        var points = layout == InkDotLayout.Concentric
            ? DanmakuVantomInkDotBullet.ConcentricRings(bounds)
            : DanmakuVantomInkDotBullet.SquareLattice(bounds, DanmakuVantomInkDotBullet.LatticeSideCount);
        for (var i = 0; i < points.Count; i++)
            field.SpawnAt(DanmakuVantomInkDotBullet.Create(points[i], i, damagePerBullet, aimSoul),
                enemy, rightBox ? "vantom.ink.right.dot" : "vantom.ink.dot", (uint)i);
    }

    private static Vector2 ComputeSlamDirection(DanmakuVantomInkCircleHost circle, DanmakuSoul? soul)
    {
        var soulY = soul != null && GodotObject.IsInstanceValid(soul.Node)
            ? soul.GetHitbox().GetCenter().Y
            : circle.Center.Y;
        var slamDown = soulY < circle.Center.Y;
        var degrees = 180f + (slamDown ? SlamSpreadDegrees : -SlamSpreadDegrees);
        return Vector2.FromAngle(Mathf.DegToRad(degrees));
    }

    private static void PlaySlamImpact()
    {
        NCombatRoom.Instance?.RadialBlur(VfxPosition.Left);
        SfxCmd.Play("event:/sfx/enemy/enemy_attacks/vantom/vantom_dismember");
        DanmakuCombatSounds.PlayColonImpact(volumeMultiplier: 2.25f);
        NGame.Instance?.ScreenShake(
            ShakeStrength.Strong,
            ShakeDuration.Normal,
            180f + Rng.Chaotic.NextFloat(-10f, 10f));
        NGame.Instance?.DoHitStop(ShakeStrength.Weak, ShakeDuration.Short);
    }

    private static async Task WaitSecondsBounded(float seconds, DanmakuBulletField field, MonsterModel enemy)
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

    private static bool IsFieldActive(DanmakuBulletField field)
    {
        if (DanmakuArenaHost.Arena?.BulletField != field)
            return false;

        var node = field.Node;
        return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
    }
}
