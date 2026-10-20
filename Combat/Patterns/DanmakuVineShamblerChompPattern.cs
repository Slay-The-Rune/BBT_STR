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
/// 灵魂若留在缺口里会被吃掉：大啃停在中段消化一会儿，下一口整段后移。
/// 吐出来时斜着飞、心跟着转，撞上框最左边再吃一击。
/// </summary>
internal static class DanmakuVineShamblerChompPattern
{
    internal const int PatternId = 50;

    /// <summary>落点要落在包围盒最左这一截里，才算撞上远离嘴的那条边。</summary>
    private const float FarLeftBandFraction = 0.22f;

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
                    if (eaten.Count > 0 && !enemy.Creature.IsDead)
                        await DigestAsync(host, enemy);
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
            // 从被吃进嘴里到开始吐出都看不见。只藏画面，判定和无敌照旧。
            hit.Soul.SetScriptHidden(true);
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
            hit.Landed |= await DanmakuBulletHit.TryApplyHitAsync(
                hit.Creature,
                enemy,
                damage,
                ignoreInvulnerability: ignoreInvulnerability);

            // 被这一口咬死时把心交还给死亡演出，不再藏着。
            if (hit.Creature.IsDead && GodotObject.IsInstanceValid(hit.Soul.Node))
                hit.Soul.SetScriptHidden(false);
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

        try
        {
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

                if (!TryPlanSlantedSpit(polygon, interior, out var spawn, out var impact, out var inward))
                {
                    ReleaseUnlaunched(hit);
                    continue;
                }

                LaunchSpit(hit, polygon, spawn, impact, inward);
            }

            var limit = DanmakuVineShamblerChompConstants.SpitMaxSeconds;
            foreach (var hit in eaten)
            {
                if (!hit.Launched || !GodotObject.IsInstanceValid(hit.Soul.Node))
                    continue;

                var speed = Mathf.Max(1f, hit.Velocity.Length());
                var need = CenterOf(hit.Soul).DistanceTo(hit.Impact) / speed + 0.12f;
                if (need > limit)
                    limit = need;
            }

            var elapsed = 0f;
            while (elapsed < limit && eaten.Exists(hit => !hit.Done))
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

                    hit.Flown += dt;
                    hit.Soul.SetSpriteRotation(hit.Tilt + hit.Spin * hit.Flown);
                    if (StepFlight(hit, dt))
                        await ImpactAsync(hit, host, enemy, damage, polygon);
                }
            }

            foreach (var hit in eaten)
            {
                if (hit.Done)
                    continue;

                if (GodotObject.IsInstanceValid(hit.Soul.Node))
                    await ImpactAsync(hit, host, enemy, damage, polygon);
                else
                    hit.Done = true;
            }
        }
        finally
        {
            SettleLaunched(eaten);
        }
    }

    /// <summary>
    /// 吃进嘴里之后把大啃按在中段，身体轻轻一挤一放。
    /// 这段时间走完，下一口才开始，节奏整段后移。
    /// </summary>
    private static async Task DigestAsync(DanmakuVineShamblerChompHost host, MonsterModel enemy)
    {
        ChompPose? pose = null;
        try
        {
            pose = TryParkChomp(enemy.Creature);
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[Chomp] digest pose failed: {ex}");
        }

        var body = TryGetBody(enemy.Creature);
        var baseScale = body?.Scale ?? Vector2.One;
        try
        {
            var elapsed = 0f;
            var duration = DanmakuVineShamblerChompConstants.DigestSeconds;
            while (elapsed < duration)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (enemy.Creature.IsDead)
                    break;

                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                elapsed += dt;
                host.TickVines(dt);
                try
                {
                    pose?.Scrub(elapsed);
                }
                catch (Exception ex)
                {
                    GD.PrintErr($"[Chomp] digest scrub failed: {ex.Message}");
                    pose = null;
                }

                if (body != null && GodotObject.IsInstanceValid(body))
                    PulseBody(body, baseScale, elapsed);
            }
        }
        finally
        {
            if (body != null && GodotObject.IsInstanceValid(body))
                body.Scale = baseScale;

            if (enemy.Creature.IsDead)
                pose?.Resume();
        }
    }

    private static void LaunchSpit(Eaten hit, Vector2[] polygon, Vector2 spawn, Vector2 impact, Vector2 inward)
    {
        PlaceCenter(hit.Soul, spawn);
        var away = spawn - impact;
        if (away.LengthSquared() < 1f)
            away = Vector2.Right;
        away = away.Normalized();
        for (var step = 0; step < 24 && Overlaps(hit.Soul, polygon); step++)
            PlaceCenter(hit.Soul, CenterOf(hit.Soul) + away * 8f);

        var direction = impact - CenterOf(hit.Soul);
        if (direction.LengthSquared() < 1f)
            direction = FlightDirection(Mathf.DegToRad(DanmakuVineShamblerChompConstants.SpitAngleDegrees));
        direction = direction.Normalized();

        hit.Impact = impact;
        hit.Inward = inward.LengthSquared() < 0.0001f ? Vector2.Right : inward.Normalized();
        hit.Velocity = direction * DanmakuVineShamblerChompConstants.SpitSpeedPxPerSec;
        hit.Tilt = direction.Angle();
        hit.Spin = (direction.Y >= 0f ? 1f : -1f) * DanmakuVineShamblerChompConstants.SpitSpinRadiansPerSec;
        hit.Flown = 0f;
        hit.Launched = true;
        // 横穿整框时不吃藤、不擦弹，伤害仍只有啃中一下和撞边一下。
        hit.Soul.SetDanmakuParticipation(false);
        hit.Soul.SetSpriteRotation(hit.Tilt);
        hit.Soul.SetScriptHidden(false);
        hit.Soul.SetSoulVisible(true);
    }

    private static async Task ImpactAsync(
        Eaten hit,
        DanmakuVineShamblerChompHost host,
        MonsterModel enemy,
        int damage,
        Vector2[] polygon)
    {
        if (GodotObject.IsInstanceValid(hit.Soul.Node))
        {
            PlaceInsideImpact(hit, polygon);
            hit.Soul.SetSpriteRotation(hit.Tilt + hit.Spin * hit.Flown);
        }

        host.FlashBorder();
        DanmakuCombatSounds.PlayPhrogLandImpact();
        await LandSpitAsync(hit, enemy, damage);
    }

    private static void PlaceInsideImpact(Eaten hit, Vector2[] polygon)
    {
        if (!GodotObject.IsInstanceValid(hit.Soul.Node))
            return;

        var inward = hit.Inward.LengthSquared() < 0.0001f ? Vector2.Right : hit.Inward.Normalized();
        if (!TrySeatInside(hit, polygon, inward))
            TrySeatInside(hit, polygon, -inward);
    }

    private static bool TrySeatInside(Eaten hit, Vector2[] polygon, Vector2 inward)
    {
        var rect = hit.Soul.GetPlayableClampWorldRect();
        var half = Mathf.Abs(inward.X) * rect.Size.X * 0.5f + Mathf.Abs(inward.Y) * rect.Size.Y * 0.5f;
        PlaceCenter(hit.Soul, hit.Impact + inward * (half + 4f));
        for (var i = 0; i < 8 && !DanmakuVineShamblerChompGeometry.ContainsPoint(polygon, CenterOf(hit.Soul)); i++)
            PlaceCenter(hit.Soul, CenterOf(hit.Soul) + inward * 8f);

        return DanmakuVineShamblerChompGeometry.ContainsPoint(polygon, CenterOf(hit.Soul));
    }

    private static bool StepFlight(Eaten hit, float delta)
    {
        if (!GodotObject.IsInstanceValid(hit.Soul.Node))
            return true;

        var speed = hit.Velocity.Length();
        if (speed < 1f)
            return true;

        var dir = hit.Velocity / speed;
        var remaining = (hit.Impact - CenterOf(hit.Soul)).Dot(dir);
        if (remaining <= 3f)
            return true;

        var step = Mathf.Min(speed * delta, remaining);
        hit.Soul.Node.Position += dir * step;
        return remaining - step <= 3f;
    }

    /// <summary>没吐出去时把还活着的心交还，避免一直藏着、不能动。</summary>
    private static void ReleaseUnlaunched(Eaten hit)
    {
        hit.Done = true;
        if (!GodotObject.IsInstanceValid(hit.Soul.Node) || hit.Creature.IsDead)
            return;

        hit.Soul.ClearSpriteRotation();
        hit.Soul.SetDanmakuParticipation(true);
        hit.Soul.ScriptedMotion = false;
        hit.Soul.ClampPolygonPlayable();
        hit.Soul.SetScriptHidden(false);
        hit.Soul.SetSoulVisible(true);
        if (hit.Soul.IsBoundToLocalPlayer())
            hit.Soul.SetInputEnabled(true);
    }

    private static void SettleLaunched(List<Eaten> eaten)
    {
        foreach (var hit in eaten)
        {
            if (!hit.Launched || !GodotObject.IsInstanceValid(hit.Soul.Node))
                continue;

            hit.Soul.ClearSpriteRotation();
            if (!hit.Creature.IsDead)
                hit.Soul.SetDanmakuParticipation(true);
        }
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
            {
                hit.Soul.ClearSpriteRotation();
                hit.Soul.ScriptedMotion = false;
                hit.Soul.SetScriptHidden(false);
            }

            return;
        }

        HaltLocalMotion(hit.Soul);
        hit.Soul.ClearSpriteRotation();
        if (!hit.Creature.IsDead)
            hit.Soul.SetDanmakuParticipation(true);
        hit.Soul.ScriptedMotion = false;
        hit.Soul.ClampPolygonPlayable();
        hit.Soul.SetScriptHidden(false);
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

            // 中途退出（敌人死了、某一口抛错）时也一定把心露出来。
            soul.SetScriptHidden(false);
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

    /// <summary>
    /// 消化停在中段时，从这一帧倒放，嘴张开把灵魂吐出来。
    /// 没停住就还是从 <c>attack_chomp</c> 末尾倒放。再不行就正放一次啃食。
    /// </summary>
    private static void PlaySpit(Creature creature)
    {
        if (creature.IsDead)
            return;

        if (TryReverseFromHold(creature))
            return;

        if (TryPlayReverse(creature))
            return;

        _ = CreatureCmd.TriggerAnim(creature, DanmakuVineShamblerChompConstants.ChompAnim, 0.05f);
    }

    private static bool TryReverseFromHold(Creature creature)
    {
        object? entry;
        try
        {
            entry = TryGetCurrentEntry(creature);
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[Chomp] spit track failed: {ex.Message}");
            return false;
        }

        if (entry == null)
            return false;

        var name = ReadAnimationName(entry);
        if (name != null && !IsChompName(name))
            return false;

        if (!TryReadFloat(entry, "TimeScale", out var scale) || Mathf.Abs(scale) > 0.02f)
            return false;

        return WriteReverseFlags(entry);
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

        SeekToEnd(entry);
        return WriteReverseFlags(entry);
    }

    private static void SeekToEnd(object entry)
    {
        var type = entry.GetType();
        var trackTime = type.GetProperty("TrackTime");
        var end = type.GetProperty("AnimationEnd") ?? type.GetProperty("AnimationTime");
        if (trackTime is not { CanWrite: true } || end?.GetValue(entry) is not { } endValue)
            return;

        if (endValue is float seconds)
            trackTime.SetValue(entry, seconds);
        else if (endValue is double secondsDouble && trackTime.PropertyType == typeof(float))
            trackTime.SetValue(entry, (float)secondsDouble);
        else if (endValue is double secondsAsDouble)
            trackTime.SetValue(entry, secondsAsDouble);
    }

    private static bool WriteReverseFlags(object entry)
    {
        var wrote = false;
        var reverse = entry.GetType().GetProperty("Reverse");
        if (reverse is { CanWrite: true } && reverse.PropertyType == typeof(bool))
        {
            reverse.SetValue(entry, true);
            wrote = true;
        }

        if (WriteFloat(entry, "TimeScale", -1f))
            wrote = true;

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

    /// <summary>
    /// 从嘴外侧沿俯角飞出，落点取这条射线打在框上最远的一下，并且要落在最左一带。
    /// 俯角太陡、会先打出上下边时，把角度收回去，直到落点仍在最左边。
    /// </summary>
    private static bool TryPlanSlantedSpit(
        Vector2[] polygon,
        Vector2 interior,
        out Vector2 spawn,
        out Vector2 impact,
        out Vector2 inward)
    {
        spawn = Vector2.Zero;
        impact = Vector2.Zero;
        inward = Vector2.Right;
        if (polygon.Length < 3)
            return false;

        if (!TryMouthSpawn(polygon, interior, out spawn))
            spawn = SpawnOutside(polygon, interior, Vector2.Right);

        var desired = Mathf.DegToRad(DanmakuVineShamblerChompConstants.SpitAngleDegrees);
        for (var attempt = 0; attempt < 9; attempt++)
        {
            var angle = desired * (1f - attempt / 8f);
            var dir = FlightDirection(angle);
            if (!TryLastHit(polygon, spawn, dir, out var hit, out var edge))
                continue;

            if (!IsFarLeft(polygon, hit))
                continue;

            impact = hit;
            inward = EdgeInward(polygon, edge);
            return true;
        }

        return TryFallbackLeftImpact(polygon, out impact, out inward);
    }

    private static Vector2 FlightDirection(float radians) =>
        new(-Mathf.Cos(radians), Mathf.Sin(radians));

    private static bool IsFarLeft(Vector2[] polygon, Vector2 point)
    {
        var bounds = DanmakuVineShamblerChompGeometry.BoundsOf(polygon);
        var width = Mathf.Max(1f, bounds.Size.X);
        return point.X <= bounds.Position.X + width * FarLeftBandFraction;
    }

    private static bool TryMouthSpawn(Vector2[] polygon, Vector2 interior, out Vector2 spawn)
    {
        spawn = Vector2.Zero;
        var origin = DanmakuVineShamblerChompGeometry.ContainsPoint(polygon, interior)
            ? interior
            : DanmakuVineShamblerChompGeometry.SafeInteriorPoint(polygon, interior);
        if (!TryFirstHit(polygon, origin, Vector2.Right, out var exit, out var edge))
            return false;

        var outward = -EdgeInward(polygon, edge);
        if (outward.Dot(Vector2.Right) < 0.15f)
            outward = Vector2.Right;
        spawn = exit + outward.Normalized() * DanmakuVineShamblerChompConstants.SpitStartGapPx;
        for (var i = 0; i < 16 && DanmakuVineShamblerChompGeometry.ContainsPoint(polygon, spawn); i++)
            spawn += Vector2.Right * 8f;
        return true;
    }

    private static bool TryFallbackLeftImpact(Vector2[] polygon, out Vector2 impact, out Vector2 inward)
    {
        var bounds = DanmakuVineShamblerChompGeometry.BoundsOf(polygon);
        var probe = new Vector2(bounds.Position.X - 12f, bounds.GetCenter().Y);
        if (!DanmakuVineShamblerChompGeometry.TryProjectToEdge(polygon, probe, out impact, out var outward)
            || impact.X > bounds.Position.X + Mathf.Max(1f, bounds.Size.X) * FarLeftBandFraction)
        {
            impact = new Vector2(bounds.Position.X, bounds.GetCenter().Y);
            inward = Vector2.Right;
            return polygon.Length >= 3;
        }

        inward = outward.LengthSquared() > 0.0001f ? -outward.Normalized() : Vector2.Right;
        return true;
    }

    private static bool TryFirstHit(Vector2[] polygon, Vector2 origin, Vector2 direction, out Vector2 point, out int edge) =>
        TryHit(polygon, origin, direction, farthest: false, out point, out edge);

    private static bool TryLastHit(Vector2[] polygon, Vector2 origin, Vector2 direction, out Vector2 point, out int edge) =>
        TryHit(polygon, origin, direction, farthest: true, out point, out edge);

    private static bool TryHit(
        Vector2[] polygon,
        Vector2 origin,
        Vector2 direction,
        bool farthest,
        out Vector2 point,
        out int edge)
    {
        point = origin;
        edge = -1;
        var best = farthest ? -1f : float.MaxValue;
        var found = false;
        var dir = direction.LengthSquared() < 0.0001f ? Vector2.Left : direction.Normalized();
        var n = polygon.Length;
        for (var i = 0; i < n; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % n];
            if (!TryRayHitEdge(origin, dir, a, b, out var distance, out var hit))
                continue;
            if (distance <= 0.75f)
                continue;

            var better = farthest ? distance > best : distance < best;
            if (!better)
                continue;

            best = distance;
            point = hit;
            edge = i;
            found = true;
        }

        return found;
    }

    private static bool TryRayHitEdge(
        Vector2 origin,
        Vector2 direction,
        Vector2 a,
        Vector2 b,
        out float distance,
        out Vector2 point)
    {
        distance = 0f;
        point = origin;
        var edge = b - a;
        var denom = direction.X * edge.Y - direction.Y * edge.X;
        if (Mathf.Abs(denom) < 0.0000001f)
            return false;

        var q = a - origin;
        var t = (q.X * edge.Y - q.Y * edge.X) / denom;
        var u = (q.X * direction.Y - q.Y * direction.X) / denom;
        if (t <= 0f || u < -0.0001f || u > 1.0001f)
            return false;

        distance = t;
        point = origin + direction * t;
        return true;
    }

    private static Vector2 EdgeInward(Vector2[] polygon, int edgeIndex)
    {
        if (edgeIndex < 0 || polygon.Length < 3)
            return Vector2.Right;

        var a = polygon[edgeIndex];
        var b = polygon[(edgeIndex + 1) % polygon.Length];
        var tangent = b - a;
        if (tangent.LengthSquared() < 0.0001f)
            return Vector2.Right;

        tangent = tangent.Normalized();
        var normal = new Vector2(-tangent.Y, tangent.X);
        var mid = (a + b) * 0.5f;
        if (!DanmakuVineShamblerChompGeometry.ContainsPoint(polygon, mid + normal * 2f))
            normal = -normal;
        return normal.LengthSquared() < 0.0001f ? Vector2.Right : normal.Normalized();
    }

    private static ChompPose? TryParkChomp(Creature creature)
    {
        if (creature.IsDead)
            return null;

        var creatureNode = NCombatRoom.Instance?.GetCreatureNode(creature);
        if (creatureNode == null)
            return null;

        var state = creatureNode.SpineAnimation.GetAnimationState();
        if (state == null)
            return null;

        var entry = InvokeGetCurrent(state);
        if (entry == null || !IsChompName(ReadAnimationName(entry)))
            entry = InvokeSetAnimation(state, DanmakuVineShamblerChompConstants.ChompSpine);
        if (entry == null || !TryReadDuration(entry, out var duration))
            return null;

        var mid = Mathf.Clamp(duration * DanmakuVineShamblerChompConstants.DigestMidFraction, 0f, duration);
        WriteBool(entry, "Reverse", false);
        WriteFloat(entry, "MixDuration", 0f);
        WriteTimeScale(entry, 0f);
        WriteTrackTime(entry, mid);
        return new ChompPose(state, entry, duration, mid);
    }

    private static Node2D? TryGetBody(Creature creature)
    {
        var visuals = NCombatRoom.Instance?.GetCreatureNode(creature)?.Visuals;
        if (visuals == null || !GodotObject.IsInstanceValid(visuals))
            return null;

        var body = visuals.GetCurrentBody();
        if (body == null || !GodotObject.IsInstanceValid(body))
            return null;

        return body;
    }

    private static void PulseBody(Node2D body, Vector2 baseScale, float elapsed)
    {
        if (!GodotObject.IsInstanceValid(body))
            return;

        var wave = Mathf.Sin(elapsed * DanmakuVineShamblerChompConstants.DigestPulseHz * Mathf.Tau);
        var squash = DanmakuVineShamblerChompConstants.DigestSquash;
        body.Scale = new Vector2(baseScale.X * (1f + wave * squash), baseScale.Y * (1f - wave * squash));
    }

    private static object? TryGetCurrentEntry(Creature creature)
    {
        var creatureNode = NCombatRoom.Instance?.GetCreatureNode(creature);
        if (creatureNode == null)
            return null;

        var state = creatureNode.SpineAnimation.GetAnimationState();
        return state == null ? null : InvokeGetCurrent(state);
    }

    private static object? InvokeGetCurrent(object state)
    {
        MethodInfo? fallback = null;
        foreach (var method in state.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public))
        {
            if (method.Name != "GetCurrent")
                continue;

            var parameters = method.GetParameters();
            if (parameters.Length == 1 && parameters[0].ParameterType == typeof(int))
            {
                try
                {
                    return method.Invoke(state, [0]);
                }
                catch (TargetInvocationException)
                {
                    return null;
                }
            }

            if (parameters.Length == 0)
                fallback = method;
        }

        if (fallback == null)
            return null;

        try
        {
            return fallback.Invoke(state, null);
        }
        catch (TargetInvocationException)
        {
            return null;
        }
    }

    private static bool IsChompName(string? name) =>
        name != null && name.Contains("chomp", StringComparison.OrdinalIgnoreCase);

    private static string? ReadAnimationName(object entry)
    {
        var animation = ReadProperty(entry, "Animation");
        return animation == null ? null : ReadProperty(animation, "Name") as string;
    }

    private static bool TryReadDuration(object entry, out float duration)
    {
        if (TryReadFloat(entry, "AnimationEnd", out duration) && duration > 0.05f)
            return true;

        var animation = ReadProperty(entry, "Animation");
        if (animation != null && TryReadFloat(animation, "Duration", out duration) && duration > 0.05f)
            return true;

        duration = 0f;
        return false;
    }

    private static object? ReadProperty(object target, string name) =>
        target.GetType().GetProperty(name)?.GetValue(target);

    private static bool TryReadFloat(object target, string name, out float value)
    {
        value = 0f;
        switch (ReadProperty(target, name))
        {
            case float number:
                value = number;
                return true;
            case double number:
                value = (float)number;
                return true;
            default:
                return false;
        }
    }

    private static void WriteTimeScale(object entry, float value) => WriteFloat(entry, "TimeScale", value);

    private static void WriteTrackTime(object entry, float value) => WriteFloat(entry, "TrackTime", value);

    private static void WriteBool(object target, string name, bool value)
    {
        var property = target.GetType().GetProperty(name);
        if (property is not { CanWrite: true } || property.PropertyType != typeof(bool))
            return;

        try
        {
            property.SetValue(target, value);
        }
        catch (TargetInvocationException)
        {
            // 这条轨道没有这个开关。
        }
    }

    private static bool WriteFloat(object target, string name, float value)
    {
        var property = target.GetType().GetProperty(name);
        if (property is not { CanWrite: true })
            return false;

        try
        {
            if (property.PropertyType == typeof(float))
                property.SetValue(target, value);
            else if (property.PropertyType == typeof(double))
                property.SetValue(target, (double)value);
            else
                return false;

            return true;
        }
        catch (TargetInvocationException)
        {
            return false;
        }
    }

    private sealed class ChompPose(object state, object entry, float duration, float mid)
    {
        internal void Scrub(float elapsed)
        {
            var track = InvokeGetCurrent(state);
            var name = track == null ? null : ReadAnimationName(track);
            if (track == null || (name != null && !IsChompName(name)))
                track = InvokeSetAnimation(state, DanmakuVineShamblerChompConstants.ChompSpine) ?? entry;

            var window = duration * DanmakuVineShamblerChompConstants.DigestMidWindowFraction;
            var wobble = Mathf.Sin(elapsed * DanmakuVineShamblerChompConstants.DigestChewHz * Mathf.Tau) * window;
            var time = Mathf.Clamp(mid + wobble, 0f, Mathf.Max(0.01f, duration));
            WriteBool(track, "Reverse", false);
            WriteTimeScale(track, 0f);
            WriteTrackTime(track, time);
        }

        internal void Resume()
        {
            var track = InvokeGetCurrent(state) ?? entry;
            WriteTimeScale(track, 1f);
        }
    }

    private sealed class Eaten(DanmakuSoul soul, Creature creature)
    {
        internal DanmakuSoul Soul { get; } = soul;

        internal Creature Creature { get; } = creature;

        internal bool Landed { get; set; }

        internal bool Done { get; set; }

        internal bool Launched { get; set; }

        internal Vector2 Velocity { get; set; }

        internal Vector2 Impact { get; set; }

        internal Vector2 Inward { get; set; }

        internal float Tilt { get; set; }

        internal float Spin { get; set; }

        internal float Flown { get; set; }
    }
}
