using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;

namespace BBT_STR.Combat.Patterns;

internal static class DanmakuMyteToxicPattern
{
    internal const int PatternId = DanmakuMytePlan.ToxicId;

    private const float CastLead = 0.49f;
    private const float Stagger = 0.72f;
    private static readonly string[] CastEffects =
        ["projectile", "toxic_goo00", "toxic_drop", "toxic_drop2", "toxic_drop3", "toxic_drop4"];

    internal static Task RunAsync(MonsterModel enemy, int damage) => RunCoreAsync(enemy, reinforced: false);

    internal static Task RunReinforcedAsync(MonsterModel enemy, int damage) => RunCoreAsync(enemy, reinforced: true);

    private static async Task RunCoreAsync(MonsterModel enemy, bool reinforced)
    {
        if (DanmakuArenaHost.Arena is not { } arena)
            return;

        var field = arena.BulletField;
        field.BeginSimulation(enemy, arena.LocalSoul);
        var generation = field.SimulationGeneration;
        DanmakuMyteProjectiles.ClearToxic(enemy);
        DanmakuSlimeSpine? pose = null;
        Node2D? caster = null;
        var home = Vector2.Zero;
        try
        {
            pose = enemy is Myte ? DanmakuSlimeSpine.TryCreate(enemy.Creature) : null;
            var bounds = arena.BulletCoordinateBounds;
            var box = bounds.Size;
            // 首槽位紧靠画框，原版 cast 的前倾会把头部送到黑底下面。
            // 让出吸口与框沿，只平移立绘，原位置的血条和意图不受影响。
            var retreat = Vector2.Zero;
            if (enemy is Myte && NCombatRoom.Instance?.GetCreatureNode(enemy.Creature)?.Visuals.GetCurrentBody() is { } body
                && body.GetParent() is CanvasItem parent)
            {
                var mouthX = DanmakuMyteProjectiles.BodyPoint(arena, enemy, bounds).X;
                var distance = Mathf.Clamp(box.X + 265f - mouthX, 0f, 235f);
                if (distance > 0f && mouthX > box.X * 0.5f)
                {
                    caster = body;
                    home = body.Position;
                    var intoParent = parent.GetGlobalTransformWithCanvas().AffineInverse() * arena.Interior.GetGlobalTransformWithCanvas();
                    retreat = intoParent.BasisXform(new Vector2(distance, 0f));
                }
            }
            var random = DanmakuPatternRandom.Create("myte.toxic");
            // 只留原版起手；弧线、爆点和溅射由弹体自身绘制，避免额外一颗飞向玩家立绘。
            foreach (var effect in CastEffects)
                pose?.HideSlot(effect);
            var count = DanmakuMytePlan.BubbleCount + (reinforced ? 1 : 0);
            var gap = reinforced ? 0.64f : Stagger;
            var lastLaunch = CastLead + (count - 1) * gap;
            var end = lastLaunch + DanmakuMytePlan.BubbleFlight + DanmakuMytePlan.BounceSeconds
                + DanmakuMytePlan.ChargeSeconds + 0.94f;
            var flip = random.Next(2) == 1;

            if (enemy is Myte)
                AimCast(enemy);
            var started = 0;
            var spawned = 0;
            var elapsed = 0f;
            while (enemy.Creature.IsAlive && field.IsSimulationLive(generation) && elapsed < end)
            {
                if (caster != null && GodotObject.IsInstanceValid(caster))
                {
                    var blend = Mathf.SmoothStep(0f, CastLead, elapsed)
                        * (1f - Mathf.SmoothStep(lastLaunch + 0.28f, lastLaunch + 0.86f, elapsed));
                    caster.Position = home + retreat * blend;
                }

                if (started < count && elapsed >= started * gap)
                {
                    SfxCmd.Play(DanmakuMytePlan.CastSfx, started == 0 ? 1f : 0.72f);
                    _ = CreatureCmd.TriggerAnim(enemy.Creature, "Cast", 0.6f);
                    started++;
                }

                if (spawned < count && elapsed >= CastLead + spawned * gap)
                {
                    var soul = DanmakuTunnelerPattern.PickTarget(arena, random);
                    var aim = DanmakuMytePlan.SpitTarget(box, soul?.GetTrailSampleCenter() ?? bounds.GetCenter(),
                        spawned, flip, random.NextSingle() * 2f - 1f);
                    var wave = DanmakuMytePlan.WaveBase(enemy.Creature.SlotName) + spawned;
                    var target = await DanmakuTunnelerAimSync.LockAsync(enemy, bounds, aim, PatternId, wave);
                    if (!enemy.Creature.IsAlive || !field.IsSimulationLive(generation))
                        return;
                    var mouth = DanmakuMyteProjectiles.BodyPoint(arena, enemy, bounds);
                    var visuals = NCombatRoom.Instance?.GetCreatureNode(enemy.Creature)?.Visuals;
                    if (enemy is Myte && visuals?.SpineBody?.GetGlobalBoneTransform("mouth_assembly") is { } bone)
                    {
                        var current = visuals.GetCurrentBody();
                        mouth = arena.Interior.GetGlobalTransformWithCanvas().AffineInverse()
                            * current.GetGlobalTransformWithCanvas() * current.ToLocal(bone.Origin);
                    }
                    DanmakuMyteProjectiles.Bubble(field, enemy, mouth, target, reinforced, spawned);
                    spawned++;
                }

                elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
            }
        }
        catch (OperationCanceledException) when (!enemy.Creature.IsAlive)
        {
        }
        finally
        {
            if (caster != null && GodotObject.IsInstanceValid(caster))
                caster.Position = home;
            if (pose?.IsValid == true)
                foreach (var effect in CastEffects)
                    pose.ShowSlot(effect);
            pose?.Dispose();
            if (field.SimulationGeneration == generation)
            {
                DanmakuMyteProjectiles.ReleaseOwned(field, enemy);
                field.EndSimulation();
            }
        }
    }

    private static void AimCast(MonsterModel enemy)
    {
        var target = LocalContext.GetMe(CombatManager.Instance?.DebugOnlyGetState())?.Creature;
        NCombatRoom.Instance?.GetCreatureNode(enemy.Creature)?.GetSpecialNode<NMyteVfx>("%NMyteVfx")?.SetTarget(target);
    }
}
