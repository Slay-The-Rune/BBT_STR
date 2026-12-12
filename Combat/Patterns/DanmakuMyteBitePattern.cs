using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat.Patterns;

internal static class DanmakuMyteBitePattern
{
    internal const int PatternId = DanmakuMytePlan.BiteId;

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
            var bounds = arena.BulletCoordinateBounds;
            var box = bounds.Size;
            var round = enemy.CombatState?.RoundNumber ?? 0;
            var seed = RunManager.Instance?.DebugOnlyGetState()?.Rng.Seed ?? 0UL;
            var side = DanmakuMytePlan.BiteSide(enemy.Creature.SlotName, round + (int)(seed & 1UL));
            var marks = fx.Add(arena.Interior, new Node2D { Name = "MytePincerTrail", ZIndex = 1, Visible = false });
            var lockProgress = 0f;
            var dashAge = -1f;
            var axis = 0f;
            var downward = false;
            marks.Draw += () => PaintStrike(marks, box, axis, downward, lockProgress, dashAge);
            var strikes = DanmakuMytePlan.BiteStrikes(reinforced);

            for (var i = 0; i < strikes.Length && field.IsSimulationLive(generation); i++)
            {
                var strike = strikes[i];
                var start = actor.Position;
                var seekTime = i == 0 ? 0.42f : strike.Rebound ? 0.16f : DanmakuMytePlan.BiteGap;
                var rough = DanmakuMyteProjectiles.Along(arena, bounds, side);
                var perch = DanmakuMytePlan.Perch(box, side, rough, DanmakuMytePlan.OutsideGap);
                var path = DanmakuMytePlan.OutsideRoute(start, perch, box, DanmakuMytePlan.OutsideGap);

                // 蹬墙时先压身再展开，用同一段缓冲时间完成下一次贴边寻位。
                actor.Play("idle_loop", speed: 2.1f);
                await DanmakuMyteProjectiles.Animate(enemy, field, generation, seekTime, (t, elapsed) =>
                {
                    var point = DanmakuMytePlan.Sample(path, Mathf.SmoothStep(0f, 1f, t));
                    var along = DanmakuMyteProjectiles.Along(arena, bounds, side);
                    point.X += (along - rough) * Mathf.SmoothStep(0.58f, 1f, t);
                    actor.Place(point, side, i == 0 ? Mathf.SmoothStep(0f, 0.7f, t) : 1f,
                        1f - (i == 0 ? 0f : 0.19f * Mathf.Sin(Mathf.Pi * Mathf.Min(elapsed / 0.16f, 1f))));
                    if (i > 0)
                    {
                        dashAge = DanmakuMytePlan.DashSeconds + elapsed;
                        marks.QueueRedraw();
                    }
                });

                var from = actor.Position;
                axis = from.X;
                downward = side == DanmakuMyteSide.Top;
                dashAge = -1f;
                marks.Show();
                // 原版第 0.1 秒是双钳开至最宽的姿态，锁线期间拉长这段预备动作。
                actor.Play("attack", speed: 0.10f / strike.LockSeconds);
                await DanmakuMyteProjectiles.Animate(enemy, field, generation, strike.LockSeconds, (t, _) =>
                {
                    lockProgress = t;
                    var charge = Mathf.SmoothStep(0f, 1f, t);
                    actor.Place(from, side, stretch: 1f - charge * 0.12f, glow: charge * 0.75f);
                    marks.QueueRedraw();
                });

                SfxCmd.Play(DanmakuMytePlan.AttackSfx);
                actor.Play("attack", start: 0.10f, speed: 1.4f);
                var other = DanmakuMytePlan.Opposite(side);
                var destination = DanmakuMytePlan.Perch(box, other, axis, DanmakuMytePlan.OutsideGap);
                var bullet = DanmakuMyteProjectiles.Bite(field, enemy, from, damage);
                await DanmakuMyteProjectiles.Animate(enemy, field, generation, DanmakuMytePlan.DashSeconds, (t, elapsed) =>
                {
                    dashAge = elapsed;
                    var point = from.Lerp(destination, t);
                    actor.Place(point, side, stretch: 1f + 0.12f * Mathf.Sin(Mathf.Pi * t), glow: 0.8f * (1f - t));
                    if (bullet != null)
                        DanmakuMyteProjectiles.Drive(bullet, point, vertical: true);
                    marks.QueueRedraw();
                });
                if (bullet != null)
                    field.RemoveBulletsWhere(candidate => ReferenceEquals(candidate, bullet));
                side = other;
            }

            var homePath = DanmakuMytePlan.OutsideRoute(actor.Position, actor.Home, box, DanmakuMytePlan.OutsideGap);
            actor.Play("idle_loop");
            await DanmakuMyteProjectiles.Animate(enemy, field, generation, 0.31f, (t, elapsed) =>
            {
                actor.Place(DanmakuMytePlan.Sample(homePath, Mathf.SmoothStep(0f, 1f, t)), side, 1f - t);
                dashAge = DanmakuMytePlan.DashSeconds + elapsed;
                marks.QueueRedraw();
            });
        }
        catch (OperationCanceledException) when (!enemy.Creature.IsAlive)
        {
        }
        finally
        {
            DanmakuMyteProjectiles.ReleaseOwned(field, enemy);
            if (field.SimulationGeneration == generation)
                field.EndSimulation();
        }
    }

    private static void PaintStrike(Node2D canvas, Vector2 box, float x, bool downward, float t, float dashAge)
    {
        var length = box.Y;
        canvas.DrawSetTransform(new Vector2(x, downward ? 0f : length), downward ? 0f : Mathf.Pi, Vector2.One);
        if (dashAge < 0f)
        {
            var end = new Vector2(0f, length);
            var glow = 0.55f + 0.45f * t;
            canvas.DrawLine(Vector2.Zero, end, new Color(1f, 0.08f, 0.1f, 0.08f + t * 0.07f), 42f);
            canvas.DrawLine(Vector2.Zero, end, new Color(1f, 0.08f, 0.14f, glow * 0.46f), 6f);
            canvas.DrawLine(Vector2.Zero, end, new Color(1f, 0.25f + t * 0.5f, 0.3f, glow), 2f);
            for (var i = 0; i < 6; i++)
            {
                var phase = (t * 0.42f + i / 6f) % 1f;
                var tip = new Vector2(0f, 10f + phase * (length - 14f));
                var color = new Color(1f, 0.27f + t * 0.32f, 0.20f, Mathf.Sin(Mathf.Pi * phase) * glow);
                canvas.DrawPolyline([tip + new Vector2(-8f, -8f), tip, tip + new Vector2(8f, -8f)], color, 2.4f, true);
            }
            // 夹角标出实际咬宽，依次收拢，最后一刻仍能看清锁线。
            for (var sign = -1; sign <= 1; sign += 2)
            {
                var edge = sign * (21f + 16f * (1f - t));
                canvas.DrawPolyline([new Vector2(edge, 0f), new Vector2(edge, 11f), new Vector2(edge - sign * 10f, 19f)],
                    new Color(1f, 0.8f, 0.48f, glow), 3f, true);
            }
            return;
        }

        // 每对颚痕在虫身通过后合拢，独立按模拟时间消退。
        for (var i = 0; i < 6; i++)
        {
            var y = (i + 0.5f) * length / 6f;
            var age = dashAge - DanmakuMytePlan.DashSeconds *
                (y + DanmakuMytePlan.OutsideGap) / (length + 2f * DanmakuMytePlan.OutsideGap);
            if (age < 0f || age >= 0.21f)
                continue;
            var fade = 1f - age / 0.21f;
            for (var sign = -1; sign <= 1; sign += 2)
            {
                var spread = sign * (6f + 22f * fade);
                var claw = new Vector2[]
                {
                    new(spread, y - 22f), new(spread * 0.40f, y + 6f),
                    new(-spread * 0.37f, y + 17f), new(spread * 0.16f, y + 3f),
                };
                canvas.DrawColoredPolygon(claw, new Color(1f, 0.17f + 0.58f * fade, 0.19f, fade * 0.86f));
            }
        }
    }
}
