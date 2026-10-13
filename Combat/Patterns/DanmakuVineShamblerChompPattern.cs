using System.Collections.Generic;
using System.Reflection;
using Godot;
using BBT_STR.Patches;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=50</c> <c>d=0</c> 藤蔓蹒跚者大啃。藤蔓把战斗框推到嘴边后收回，朝嘴的一边被咬下一块，
/// 咀嚼时穿插紧绕藤蔓。挥击再按咬点把框拧过去，藤跟着框转。离场时保持啃过的形状。
/// 灵魂若留在缺口里会被吃掉，吐出来撞回框上再吃一击。
/// </summary>
internal static class DanmakuVineShamblerChompPattern
{
    internal const int PatternId = 50;

    internal static async Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var damage = Math.Max(1, damagePerBullet);
        var vineDamage = VineShamblerIntents.GraspingVinesDamage;
        arena.SetOuterSize(DanmakuArena.ArenaSize);
        var host = new DanmakuVineShamblerChompHost(arena);
        var field = arena.BulletField;
        var simulating = false;
        try
        {
            await host.PushTowardMouthAsync(enemy);
            await host.RetractVinesAsync();
            simulating = true;
            try
            {
                field.BeginSimulation(enemy, arena.LocalSoul);
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[Chomp] bullet field failed: {ex}");
            }

            for (var bite = 0; bite < DanmakuVineShamblerChompConstants.BiteCount; bite++)
            {
                if (enemy.Creature.IsDead || !GodotObject.IsInstanceValid(arena.Node))
                    break;

                if (!TryResolveBite(host, bite, out var plan))
                {
                    GD.PrintErr($"[Chomp] bite {bite} skipped");
                    continue;
                }

                try
                {
                    await host.ShowTelegraphAsync(plan);
                    if (enemy.Creature.IsDead)
                        break;

                    PlayChomp(enemy);
                    var vines = bite >= DanmakuVineShamblerChompConstants.BiteCount - 1
                        ? DanmakuVineShamblerChompConstants.ChewVinesFinalBite
                        : DanmakuVineShamblerChompConstants.ChewVinesPerBite;
                    TrySpawnChewVine(field, enemy, host, bite, 0, vineDamage);
                    if (vines > 1)
                    {
                        await host.HoldAsync(DanmakuVineShamblerChompConstants.BiteWindupSeconds * 0.45f);
                        if (!enemy.Creature.IsDead)
                            TrySpawnChewVine(field, enemy, host, bite, 1, vineDamage);
                        await host.HoldAsync(DanmakuVineShamblerChompConstants.BiteWindupSeconds * 0.55f);
                    }
                    else
                    {
                        await host.HoldAsync(DanmakuVineShamblerChompConstants.BiteWindupSeconds);
                    }

                    if (enemy.Creature.IsDead)
                        break;

                    var eaten = CaptureEaten(arena, host.Polygon, plan.Kept);
                    BeginEaten(eaten);
                    host.CommitBite(plan);
                    NGame.Instance?.ScreenShake(ShakeStrength.Medium, ShakeDuration.Short);
                    await DamageEatenAsync(eaten, enemy, damage, ignoreInvulnerability: false);
                    await SpitAsync(arena, host, enemy, eaten, damage);

                    if (bite >= DanmakuVineShamblerChompConstants.BiteCount - 1)
                        break;

                    await host.HoldAsync(DanmakuVineShamblerChompConstants.AfterBiteSeconds);
                    PlaySwipe(enemy);
                    await host.RotateFromBiteAsync(plan);
                }
                catch (Exception ex)
                {
                    GD.PrintErr($"[Chomp] bite {bite} aborted: {ex}");
                    host.HideChunk();
                }
            }

            try
            {
                await DanmakuVineShamblerGraspingVinesPattern.WaitWhileHotAsync(
                    field,
                    DanmakuVineShamblerGraspingVinesConstants.TelegraphSeconds
                        + DanmakuVineShamblerGraspingVinesConstants.GrowSeconds
                        + DanmakuVineShamblerGraspingVinesConstants.HoldSeconds,
                    host.Pump);
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[Chomp] vine wait failed: {ex}");
            }
            await host.HoldAsync(DanmakuVineShamblerChompConstants.PauseBeforeRestoreSeconds);
        }
        finally
        {
            if (simulating)
                field.EndSimulation();

            ReleaseScripted(arena);
            try
            {
                if (DanmakuPhase.WillHideArenaAfterThisMove)
                    host.KeepShapeForExit();
                else
                    await host.RestoreAsync();
            }
            finally
            {
                if (!host.KeptForExit)
                    host.Dispose();
            }
        }
    }

    /// <summary>精细切口失败或抛错时改用直缺口，避免整段啃咬被跳过。</summary>
    private static bool TryResolveBite(DanmakuVineShamblerChompHost host, int bite, out DanmakuVineShamblerChompGeometry.BitePlan plan)
    {
        try
        {
            if (host.TryPlanBite(bite, out plan))
                return true;
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[Chomp] bite {bite} planner threw: {ex}");
        }

        GD.PrintErr($"[Chomp] bite {bite} using simple notch");
        try
        {
            return host.TryPlanSimpleBite(bite, out plan);
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[Chomp] bite {bite} simple notch threw: {ex}");
            plan = default;
            return false;
        }
    }

    /// <summary>咀嚼时借一根 <c>id=49</c> 的藤，瞄灵魂。不挂缠结，伤害沿用紧绕藤蔓。</summary>
    private static void SpawnChewVine(
        DanmakuBulletField field,
        MonsterModel enemy,
        DanmakuVineShamblerChompHost host,
        int bite,
        int ordinal,
        int damage)
    {
        var slots = DanmakuVineShamblerGraspingVinesConstants.Slots;
        if (slots.Length == 0)
            return;

        var index = (bite * 2 + ordinal) % slots.Length;
        var slot = slots[index];
        if (ordinal > 0)
        {
            var previous = slots[(bite * 2) % slots.Length];
            if (slot.Side == previous.Side)
            {
                for (var j = 1; j < slots.Length; j++)
                {
                    var alternate = slots[(index + j) % slots.Length];
                    if (alternate.Side == previous.Side)
                        continue;

                    slot = alternate;
                    break;
                }
            }
        }

        DanmakuVineShamblerGraspingVinesPattern.SpawnAimed(
            field,
            enemy,
            slot.Side,
            slot.Along,
            damage,
            host.Polygon);
    }

    private static void TrySpawnChewVine(
        DanmakuBulletField field,
        MonsterModel enemy,
        DanmakuVineShamblerChompHost host,
        int bite,
        int ordinal,
        int damage)
    {
        try
        {
            SpawnChewVine(field, enemy, host, bite, ordinal, damage);
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[Chomp] chew vine {bite}.{ordinal} failed: {ex}");
        }
    }

    private static List<Eaten> CaptureEaten(DanmakuArena arena, Vector2[] previous, Vector2[] next)
    {
        var eaten = new List<Eaten>();
        var combatState = CombatManager.Instance?.DebugOnlyGetState();
        foreach (var soul in arena.Souls)
        {
            if (!soul.ParticipatesInDanmaku || !GodotObject.IsInstanceValid(soul.Node))
                continue;
            if (soul.BoundPlayerNetId is not ulong netId)
                continue;

            var center = soul.GetPlayableClampWorldRect().GetCenter();
            var towardMouth = center + Vector2.Right * DanmakuVineShamblerChompConstants.MouthEatBiasPx;
            if (!WasBitten(previous, next, center) && !WasBitten(previous, next, towardMouth))
                continue;

            var creature = combatState?.Players.FirstOrDefault(player => player.NetId == netId)?.Creature;
            if (creature == null || creature.IsDead)
                continue;

            eaten.Add(new Eaten(soul, creature));
        }

        return eaten;
    }

    /// <summary>点原先在框里、这一口之后不在了，才算被啃到。探出旧框的点不算。</summary>
    private static bool WasBitten(Vector2[] previous, Vector2[] next, Vector2 point) =>
        DanmakuVineShamblerChompGeometry.ContainsPoint(previous, point)
        && !DanmakuVineShamblerChompGeometry.ContainsPoint(next, point);

    private static void BeginEaten(List<Eaten> eaten)
    {
        foreach (var hit in eaten)
        {
            if (!GodotObject.IsInstanceValid(hit.Soul.Node))
                continue;

            hit.Soul.ScriptedMotion = true;
            hit.Soul.SetInputEnabled(false);
            hit.Soul.SetSoulVisible(false);
            HaltLocalMotion(hit.Soul);
        }
    }

    private static async Task DamageEatenAsync(List<Eaten> eaten, MonsterModel enemy, int damage, bool ignoreInvulnerability)
    {
        foreach (var hit in eaten)
        {
            if (hit.Creature.IsDead)
                continue;

            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (GodotObject.IsInstanceValid(hit.Soul.Node))
                hit.Soul.SetSoulVisible(true);

            hit.Landed |= await DanmakuBulletHit.TryApplyHitAsync(
                hit.Creature,
                enemy,
                damage,
                ignoreInvulnerability: ignoreInvulnerability);
            if (!hit.Creature.IsDead && GodotObject.IsInstanceValid(hit.Soul.Node))
                hit.Soul.SetSoulVisible(false);
        }
    }

    private static async Task SpitAsync(
        DanmakuArena arena,
        DanmakuVineShamblerChompHost host,
        MonsterModel enemy,
        List<Eaten> eaten,
        int damage)
    {
        if (eaten.Count == 0 || enemy.Creature.IsDead)
            return;

        PlaySpit(enemy.Creature);
        await host.HoldAsync(DanmakuVineShamblerChompConstants.SpitWindupSeconds);
        if (!GodotObject.IsInstanceValid(arena.Node))
            return;

        var polygon = host.Polygon;
        var interior = DanmakuVineShamblerChompGeometry.SafeInteriorPoint(polygon, host.Core);
        foreach (var hit in eaten)
        {
            if (hit.Creature.IsDead || !GodotObject.IsInstanceValid(hit.Soul.Node))
            {
                hit.Done = true;
                continue;
            }

            var spawn = SpawnOutside(polygon, interior, Vector2.Right);
            PlaceCenter(hit.Soul, spawn);
            for (var step = 0; step < 24 && Overlaps(hit.Soul, polygon); step++)
                PlaceCenter(hit.Soul, CenterOf(hit.Soul) + Vector2.Right * 8f);

            var direction = interior - CenterOf(hit.Soul);
            if (direction.LengthSquared() < 1f)
                direction = Vector2.Left;
            hit.Velocity = direction.Normalized() * DanmakuVineShamblerChompConstants.SpitSpeedPxPerSec;
            hit.Soul.SetSoulVisible(true);
        }

        var elapsed = 0f;
        while (elapsed < DanmakuVineShamblerChompConstants.SpitMaxSeconds && eaten.Exists(hit => !hit.Done))
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            elapsed += dt;
            host.TickVines(dt);
            foreach (var hit in eaten)
            {
                if (hit.Done || !GodotObject.IsInstanceValid(hit.Soul.Node))
                {
                    hit.Done = true;
                    continue;
                }

                if (StepFlight(hit, polygon, dt))
                    await LandSpitAsync(hit, enemy, damage);
            }
        }

        foreach (var hit in eaten)
        {
            if (hit.Done)
                continue;

            if (GodotObject.IsInstanceValid(hit.Soul.Node))
                PlaceCenter(hit.Soul, interior);
            await LandSpitAsync(hit, enemy, damage);
        }
    }

    private static bool StepFlight(Eaten hit, Vector2[] polygon, float delta)
    {
        var travel = hit.Velocity * delta;
        var distance = travel.Length();
        var steps = Math.Max(1, Mathf.CeilToInt(distance / 6f));
        var step = travel / steps;
        for (var i = 0; i < steps; i++)
        {
            hit.Soul.Node.Position += step;
            if (!Overlaps(hit.Soul, polygon))
                continue;

            return true;
        }

        return false;
    }

    private static async Task LandSpitAsync(Eaten hit, MonsterModel enemy, int damage)
    {
        hit.Done = true;
        if (!GodotObject.IsInstanceValid(hit.Soul.Node))
            return;

        hit.Soul.ScriptedMotion = false;
        hit.Soul.ClampPolygonPlayable();
        hit.Soul.ScriptedMotion = true;
        NGame.Instance?.ScreenShake(ShakeStrength.Weak, ShakeDuration.Short);
        if (!hit.Creature.IsDead)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (hit.Landed)
            {
                await DanmakuBulletHit.TryApplyHitAsync(
                    hit.Creature,
                    enemy,
                    damage,
                    ignoreInvulnerability: true);
            }
            else
            {
                await DanmakuBulletHit.TryApplyHitAsync(hit.Creature, enemy, damage);
            }
        }

        if (!GodotObject.IsInstanceValid(hit.Soul.Node) || hit.Creature.IsDead)
        {
            if (GodotObject.IsInstanceValid(hit.Soul.Node))
                hit.Soul.ScriptedMotion = false;
            return;
        }

        HaltLocalMotion(hit.Soul);
        hit.Soul.ScriptedMotion = false;
        hit.Soul.ClampPolygonPlayable();
        hit.Soul.SetSoulVisible(true);
        if (hit.Soul.IsBoundToLocalPlayer())
            hit.Soul.SetInputEnabled(true);
    }

    private static Vector2 SpawnOutside(Vector2[] polygon, Vector2 interior, Vector2 axis)
    {
        var point = interior;
        for (var i = 0; i < 48; i++)
        {
            point += axis * 10f;
            if (!DanmakuVineShamblerChompGeometry.ContainsPoint(polygon, point))
                break;
        }

        return point + axis * DanmakuVineShamblerChompConstants.SpitStartGapPx;
    }

    private static bool Overlaps(DanmakuSoul soul, Vector2[] polygon)
    {
        var rect = soul.GetPlayableClampWorldRect();
        return DanmakuVineShamblerChompGeometry.ContainsPoint(polygon, rect.GetCenter())
            || DanmakuVineShamblerChompGeometry.RectOverlapsPolygon(rect, polygon);
    }

    private static Vector2 CenterOf(DanmakuSoul soul) => soul.GetPlayableClampWorldRect().GetCenter();

    private static void PlaceCenter(DanmakuSoul soul, Vector2 center)
    {
        var bounds = soul.GetPlayableClampBoundsInNode();
        soul.Node.Position = center - bounds.GetCenter();
    }

    private static void HaltLocalMotion(DanmakuSoul soul)
    {
        soul.SetPhysicsDucking(false);
        if (soul.IsBoundToLocalPlayer())
            DanmakuBlueSoulGameplay.HaltScripted();
    }

    private static void ReleaseScripted(DanmakuArena arena)
    {
        foreach (var soul in arena.Souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node))
                continue;

            var wasScripted = soul.ScriptedMotion;
            soul.ScriptedMotion = false;
            if (!wasScripted || !soul.ParticipatesInDanmaku)
                continue;

            HaltLocalMotion(soul);
            soul.ClampPolygonPlayable();
            soul.SetSoulVisible(true);
            if (soul.IsBoundToLocalPlayer())
                soul.SetInputEnabled(true);
        }
    }

    private static void PlayChomp(MonsterModel enemy)
    {
        if (enemy.Creature.IsDead)
            return;

        SfxCmd.Play(DanmakuVineShamblerChompConstants.ChompSfx);
        _ = CreatureCmd.TriggerAnim(
            enemy.Creature,
            DanmakuVineShamblerChompConstants.ChompAnim,
            DanmakuVineShamblerChompConstants.BiteWindupSeconds);
    }

    private static void PlaySwipe(MonsterModel enemy)
    {
        if (enemy.Creature.IsDead)
            return;

        SfxCmd.Play(DanmakuVineShamblerChompConstants.SwipeSfx);
        _ = CreatureCmd.TriggerAnim(
            enemy.Creature,
            DanmakuVineShamblerChompConstants.SwipeAnim,
            DanmakuVineShamblerChompConstants.SwipeImpactSeconds);
    }

    /// <summary>倒放原版 <c>attack_chomp</c>，把吃进去的灵魂吐出来。片段播不上就再放一次正放啃食。</summary>
    private static void PlaySpit(Creature creature)
    {
        if (creature.IsDead)
            return;

        if (TryPlayReverse(creature))
            return;

        _ = CreatureCmd.TriggerAnim(creature, DanmakuVineShamblerChompConstants.ChompAnim, 0.05f);
    }

    private static bool TryPlayReverse(Creature creature)
    {
        var creatureNode = NCombatRoom.Instance?.GetCreatureNode(creature);
        if (creatureNode == null)
            return false;

        var state = creatureNode.SpineAnimation.GetAnimationState();
        if (state == null)
            return false;

        var entry = InvokeSetAnimation(state, DanmakuVineShamblerChompConstants.ChompSpine);
        if (entry == null)
            return false;

        var wrote = false;
        var type = entry.GetType();
        var reverse = type.GetProperty("Reverse");
        if (reverse is { CanWrite: true } && reverse.PropertyType == typeof(bool))
        {
            reverse.SetValue(entry, true);
            wrote = true;
        }

        var timeScale = type.GetProperty("TimeScale");
        if (timeScale is { CanWrite: true })
        {
            if (timeScale.PropertyType == typeof(float))
                timeScale.SetValue(entry, -1f);
            else if (timeScale.PropertyType == typeof(double))
                timeScale.SetValue(entry, -1d);
            wrote = true;
        }

        var trackTime = type.GetProperty("TrackTime");
        var end = type.GetProperty("AnimationEnd") ?? type.GetProperty("AnimationTime");
        if (trackTime is { CanWrite: true } && end?.GetValue(entry) is { } endValue)
        {
            if (endValue is float seconds)
                trackTime.SetValue(entry, seconds);
            else if (endValue is double secondsDouble && trackTime.PropertyType == typeof(float))
                trackTime.SetValue(entry, (float)secondsDouble);
            else if (endValue is double secondsAsDouble)
                trackTime.SetValue(entry, secondsAsDouble);
        }

        return wrote;
    }

    private static object? InvokeSetAnimation(object state, string animation)
    {
        foreach (var method in state.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public))
        {
            if (method.Name != "SetAnimation")
                continue;

            var parameters = method.GetParameters();
            try
            {
                if (parameters.Length == 3
                    && parameters[0].ParameterType == typeof(string)
                    && parameters[1].ParameterType == typeof(bool)
                    && parameters[2].ParameterType == typeof(int))
                    return method.Invoke(state, [animation, false, 0]);

                if (parameters.Length == 3
                    && parameters[0].ParameterType == typeof(int)
                    && parameters[1].ParameterType == typeof(string)
                    && parameters[2].ParameterType == typeof(bool))
                    return method.Invoke(state, [0, animation, false]);
            }
            catch (TargetInvocationException)
            {
                return null;
            }
        }

        return null;
    }

    private sealed class Eaten(DanmakuSoul soul, Creature creature)
    {
        internal DanmakuSoul Soul { get; } = soul;

        internal Creature Creature { get; } = creature;

        internal bool Landed { get; set; }

        internal bool Done { get; set; }

        internal Vector2 Velocity { get; set; }
    }
}
