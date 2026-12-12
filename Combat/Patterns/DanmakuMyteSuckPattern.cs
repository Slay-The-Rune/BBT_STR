using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat.Patterns;

internal static class DanmakuMyteSuckPattern
{
    internal const int PatternId = DanmakuMytePlan.SuckId;
    private const float ApproachSeconds = 0.36f;
    private const float InletGap = 53f;

    internal static Task RunAsync(MonsterModel enemy, int damage) => RunCoreAsync(enemy, damage, reinforced: false);

    internal static Task RunReinforcedAsync(MonsterModel enemy, int damage) => RunCoreAsync(enemy, damage, reinforced: true);

    private static async Task RunCoreAsync(MonsterModel enemy, int damage, bool reinforced)
    {
        if (DanmakuArenaHost.Arena is not { } arena)
            return;

        var field = arena.BulletField;
        field.BeginSimulation(enemy, arena.LocalSoul);
        var generation = field.SimulationGeneration;
        try
        {
            using var actor = new DanmakuMyteActor(arena, enemy);
            using var fx = new DanmakuMyteFx();
            var box = arena.BulletCoordinateBounds.Size;
            var round = enemy.CombatState?.RoundNumber ?? 0;
            var seed = RunManager.Instance?.DebugOnlyGetState()?.Rng.Seed ?? 0UL;
            var mouth = DanmakuMytePlan.SuckSide(enemy.Creature.SlotName, round + (int)(seed & 1UL));
            var perch = DanmakuMytePlan.Perch(box, mouth, box.Y * 0.5f, InletGap);
            var approach = DanmakuMytePlan.OutsideRoute(actor.Position, perch, box, DanmakuMytePlan.OutsideGap);
            var air = fx.Add(arena.Interior, new Node2D { Name = "MyteWind" });
            arena.Interior.MoveChild(air, 0);
            var zone = fx.Add(arena.Interior, new Node2D { Name = "MyteInlet", ZIndex = 1 });
            var onLeft = mouth == DanmakuMyteSide.Left;
            var arc = DanmakuMytePlan.MouthArc(onLeft);
            var pressure = 0f;
            var clock = 0f;
            var flow = 0f;
            var active = false;
            air.Draw += () => PaintWind(air, box, onLeft, flow, pressure, active);
            zone.Draw += () => PaintMouth(zone, arc, onLeft, clock, pressure, active);
            zone.Position = MouthCenter(box, mouth);
            await DanmakuMyteProjectiles.Animate(enemy, field, generation, ApproachSeconds, (t, elapsed) =>
            {
                var eased = Mathf.SmoothStep(0f, 1f, t);
                actor.Place(DanmakuMytePlan.Sample(approach, eased), mouth, eased);
                clock = elapsed;
                zone.QueueRedraw();
            });
            if (!field.IsSimulationLive(generation))
                return;

            // 第 0.34 秒口器已展开，原版的直线风特效尚未出现，后续风环由吸力时钟驱动。
            actor.Play("suck", start: 0.34f, speed: 0f);
            SfxCmd.Play(DanmakuMytePlan.SuckSfx);
            var hazard = DanmakuMyteProjectiles.Mouth(field, enemy, zone.Position, damage);
            var times = DanmakuMytePlan.DebrisTimes(reinforced, 6 + DanmakuPatternRandom.Create("myte.suck").Next(3));
            var spawned = 0;
            var duration = reinforced ? DanmakuMytePlan.SuckReinforcedDuration : DanmakuMytePlan.SuckDuration;
            Vector2[]? swapRoute = null;
            var lastSuction = DanmakuMytePlan.SteadySuction;
            var lastTime = 0f;

            await DanmakuMyteProjectiles.Animate(enemy, field, generation, duration, (_, elapsed) =>
            {
                var suction = DanmakuMytePlan.Suction(elapsed, reinforced);
                active = suction > 0f;
                if (reinforced && elapsed >= DanmakuMytePlan.SuckHalf && swapRoute == null)
                {
                    mouth = DanmakuMytePlan.Opposite(mouth);
                    onLeft = mouth == DanmakuMyteSide.Left;
                    arc = DanmakuMytePlan.MouthArc(onLeft);
                    perch = DanmakuMytePlan.Perch(box, mouth, box.Y * 0.5f, InletGap);
                    swapRoute = DanmakuMytePlan.OutsideRoute(actor.Position, perch, box, DanmakuMytePlan.OutsideGap);
                    zone.Position = MouthCenter(box, mouth);
                    // 两次吸口必须各有弹体编号，否则联机命中账本会吞掉换边后的第二次碰撞。
                    if (hazard != null)
                        field.RemoveBulletsWhere(candidate => ReferenceEquals(candidate, hazard));
                    hazard = null;
                    actor.Play("idle_loop", speed: 2f);
                }

                if (!active && swapRoute != null)
                {
                    var t = (elapsed - DanmakuMytePlan.SuckHalf) / DanmakuMytePlan.SideSwapWarning;
                    actor.Place(DanmakuMytePlan.Sample(swapRoute, Mathf.SmoothStep(0f, 1f, t)), mouth);
                }
                else if (lastSuction == 0f)
                {
                    actor.Play("suck", start: 0.34f, speed: 0f);
                    hazard = DanmakuMyteProjectiles.Mouth(field, enemy, zone.Position, damage);
                }

                var pulse = suction > DanmakuMytePlan.SteadySuction;
                if (suction > lastSuction)
                    SfxCmd.Play(DanmakuMytePlan.SuckSfx, pulse ? 0.72f : 1f);
                var local = swapRoute == null ? elapsed : elapsed - DanmakuMytePlan.SuckHalf - DanmakuMytePlan.SideSwapWarning;
                var phase = local % DanmakuMytePlan.PulseCycle;
                // 强吸前先聚拢风环，脉冲切换时相位连续。
                pressure = reinforced && active ? Mathf.SmoothStep(0.47f, DanmakuMytePlan.PulseSpikeAfter, phase) : 0f;
                flow += (elapsed - lastTime) * (1f + 0.62f * pressure);
                clock = elapsed;
                lastTime = elapsed;
                lastSuction = suction;
                DanmakuMyteProjectiles.SetWind(DanmakuMytePlan.Signed(suction, mouth));
                if (active)
                    actor.Place(perch, mouth, stretch: 1f + 0.04f * Mathf.Sin(flow * 10f) + pressure * 0.08f, glow: pressure * 0.54f);
                air.QueueRedraw();
                zone.QueueRedraw();
                while (spawned < times.Length && elapsed >= times[spawned])
                {
                    SpawnDebris(field, enemy, box, mouth, damage, spawned);
                    spawned++;
                }
            });

            DanmakuMyteProjectiles.SetWind(0f);
            DanmakuMyteProjectiles.ReleaseOwned(field, enemy);
            air.Hide();
            zone.Hide();
            actor.Play("idle_loop");
            var home = DanmakuMytePlan.OutsideRoute(actor.Position, actor.Home, box, DanmakuMytePlan.OutsideGap);
            await DanmakuMyteProjectiles.Animate(enemy, field, generation, 0.30f, (t, _) =>
            {
                var eased = Mathf.SmoothStep(0f, 1f, t);
                actor.Place(DanmakuMytePlan.Sample(home, eased), mouth, 1f - eased);
            });
        }
        catch (OperationCanceledException) when (!enemy.Creature.IsAlive)
        {
        }
        finally
        {
            DanmakuMyteProjectiles.SetWind(0f);
            DanmakuMyteProjectiles.ReleaseOwned(field, enemy);
            if (field.SimulationGeneration == generation)
                field.EndSimulation();
        }
    }

    private static void SpawnDebris(
        DanmakuBulletField field, MonsterModel enemy, Vector2 box, DanmakuMyteSide mouth, int damage, int index)
    {
        var onRight = mouth == DanmakuMyteSide.Right;
        var lane = ((index * 3) % 7 + 1) / 8f;
        var start = new Vector2(onRight ? -12f : box.X + 12f, box.Y * lane);
        var velocity = new Vector2(onRight ? 200f : -200f, 0f);
        DanmakuMyteProjectiles.Debris(field, enemy, start, velocity, onRight ? box.X : 0f, onRight, damage);
    }

    private static Vector2 MouthCenter(Vector2 box, DanmakuMyteSide side) =>
        side == DanmakuMyteSide.Right ? new Vector2(box.X, box.Y * 0.5f) : new Vector2(0f, box.Y * 0.5f);

    private static void PaintMouth(Node2D canvas, Vector2[] arc, bool onLeft, float clock, float pressure, bool active)
    {
        var pulse = 0.5f + 0.5f * Mathf.Sin(clock * 16f);
        var intensity = active ? 0.87f + pressure * 0.13f : 0.3f + pulse * 0.66f;
        var rim = new Color(1f, active ? 0.32f : 0.78f, 0.21f, intensity);
        canvas.DrawColoredPolygon(arc, new Color(1f, 0.08f, 0.10f, active ? 0.29f + pressure * 0.14f : 0.12f));
        canvas.DrawPolyline(arc, new Color(1f, 0.06f, 0.1f, 0.21f * intensity), 7f, true);
        canvas.DrawPolyline(arc, rim, 2f, true);
        for (var i = 4; i < arc.Length - 1; i += 4)
        {
            var tip = arc[i] * (0.8f - pressure * 0.06f);
            canvas.DrawColoredPolygon([arc[i - 1], tip, arc[i + 1]], rim);
        }
        var dir = onLeft ? 1f : -1f;
        for (var i = 0; i < 2; i++)
        {
            var offset = dir * (8f + i * 13f + pulse * 5f);
            canvas.DrawPolyline([new(offset + dir * 8f, -9f), new(offset, 0f), new(offset + dir * 8f, 9f)],
                new Color(1f, 0.87f, 0.73f, intensity), 2.5f, true);
        }
    }

    private static void PaintWind(Node2D canvas, Vector2 box, bool onLeft, float time, float pressure, bool active)
    {
        if (!active)
            return;
        var wind = DanmakuMyteSprites.Wind;
        var ring = DanmakuMyteSprites.Ring;
        var sign = onLeft ? -1f : 1f;
        var mouth = new Vector2(onLeft ? 0f : box.X, box.Y * 0.5f);
        // 从框对侧逐丝加速汇入口器。风始终画在弹体下方，毒液和橘红碎屑另占前景。
        for (var i = 0; i < 16; i++)
        {
            var t = (time * (0.88f + 0.093f * (i % 5)) + i * 0.618f) % 1f;
            var progress = t * (0.58f + 0.42f * t);
            var y = ((i + 0.5f) / 16f - 0.5f) * box.Y * 0.94f;
            var origin = new Vector2(sign * box.X, -y - 11f * Mathf.Sin(i * 2.9f + time * 4f));
            var position = mouth - origin * (1f - progress);
            var length = Mathf.Min(46f + (i % 5) * 12f + pressure * 22f, 1.9f * box.X * Mathf.Min(progress, 1f - progress));
            var fade = Mathf.Sin(t * Mathf.Pi);
            canvas.DrawSetTransform(position, origin.Angle(), Vector2.One);
            canvas.DrawTextureRect(wind, new Rect2(-length / 2f, -1.5f, length, 3f), false,
                new Color(0.63f, 0.88f, 1f, fade * (0.56f + pressure * 0.28f)));
        }

        for (var i = 0; i < 6; i++)
        {
            var t = (time * 1.15f + i / 6f) % 1f;
            var pos = mouth - Vector2.Right * sign * (1f - t) * box.X * 0.90f;
            var diameter = Mathf.Lerp(box.Y * 0.61f, 18f, t);
            var fade = Mathf.Sin(Mathf.Pi * t) * (i % 2 == 0 ? 0.55f : pressure * 0.55f);
            canvas.DrawSetTransform(pos, Mathf.Sin(time * 5f + t * 4f) * 0.05f, Vector2.One);
            canvas.DrawTextureRect(ring, new Rect2(-diameter * 0.11f, -diameter * 0.5f, diameter * 0.22f, diameter),
                false, new Color(0.74f, 0.91f, 1f, fade));
            if (fade > 0.02f)
            {
                canvas.DrawSetTransform(pos, 0f, new Vector2(0.22f, 1f));
                var spin = time * 4.8f + i * 1.8f;
                canvas.DrawArc(Vector2.Zero, diameter * 0.475f, spin, spin + 1.65f, 14,
                    new Color(0.65f, 0.93f, 1f, fade * 0.84f), 3.2f, true);
            }
        }
    }
}
