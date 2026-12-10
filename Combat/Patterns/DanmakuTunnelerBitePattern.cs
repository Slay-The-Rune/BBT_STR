using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

internal static class DanmakuTunnelerBitePattern
{
    internal const int PatternId = 110;

    private const float TelegraphSeconds = 0.55f;
    private const float LungeSeconds = 0.16f;
    private const float ContactSeconds = 0.16f;
    private const float RecoverSeconds = 0.34f;
    private const string AttackSfx = "event:/sfx/enemy/enemy_attacks/burrowing_bug/burrowing_bug_attack";

    internal static async Task RunAsync(MonsterModel enemy, int damage)
    {
        if (DanmakuArenaHost.Arena is not { } arena)
            return;

        var bounds = arena.BulletCoordinateBounds;
        var field = arena.BulletField;
        var random = DanmakuPatternRandom.Create("tunneler.bite");
        var side = random.Next(2) == 0 ? -1 : 1;
        var warning = new Node2D { Name = "TunnelerBiteWarning", ZIndex = 1, Visible = false };
        var zone = new Rect2();
        var flash = 0f;
        warning.Draw += () =>
        {
            warning.DrawRect(zone, new Color(0.94f, 0.11f, 0.16f, 0.14f + 0.27f * flash));
            warning.DrawRect(zone, new Color(1f, 0.29f, 0.31f, 0.65f + 0.3f * flash), false, 2f);
        };
        arena.Interior.AddChild(warning);
        field.BeginSimulation(enemy, arena.LocalSoul);
        var generation = field.SimulationGeneration;

        try
        {
            using var actor = DanmakuTunnelerVisuals.Create(arena, enemy);
            var width = bounds.Size.X * 0.4f;
            var height = Mathf.Min(100f, bounds.Size.Y);

            for (var round = 0; round < 3; round++, side = -side)
            {
                var target = DanmakuTunnelerPattern.PickTarget(arena, random);
                var aim = target?.GetTrailSampleCenter() ?? bounds.GetCenter();
                var targetY = (await DanmakuTunnelerAimSync.LockAsync(enemy, bounds, aim, PatternId, round)).Y;
                var y = Mathf.Clamp(targetY, bounds.Position.Y + height * 0.5f, bounds.End.Y - height * 0.5f);
                var edge = side < 0 ? bounds.Position.X : bounds.End.X;
                zone = new Rect2(side < 0 ? edge : edge - width, y - height * 0.5f, width, height);
                var rest = new Vector2(edge + side * 106f, y + 72f);
                var outside = rest + new Vector2(side * 76f, 0f);
                var facingRight = side < 0;

                actor?.Play("idle_loop");
                actor?.Place(outside, 1f, facingRight, 3);
                actor?.SetVisible(true);
                await DanmakuTunnelerPattern.Animate(enemy, 0.20f, t => actor?.Place(outside.Lerp(rest, EaseOut(t)), 1f, facingRight, 3));

                var rocks = random.Next(4, 6);
                var thrown = 0;
                warning.Show();
                DanmakuCombatSounds.PlayAlert();
                await DanmakuTunnelerPattern.Animate(enemy, TelegraphSeconds, t =>
                {
                    flash = 0.5f + 0.5f * Mathf.Cos(t * Mathf.Tau * 3f);
                    warning.QueueRedraw();
                    var scrape = new Vector2(Mathf.Sin(t * Mathf.Tau * 3f) * side * 7f, Mathf.Abs(Mathf.Sin(t * Mathf.Tau * 3f)) * 9f);
                    actor?.Place(rest + scrape, 1f, facingRight, 3);

                    while (thrown < rocks && t >= 0.10f + thrown * 0.17f)
                    {
                        ThrowDirt(field, enemy, damage, random, edge, y, side, thrown);
                        thrown++;
                    }
                });

                actor?.Play("attack", LungeSeconds + ContactSeconds + RecoverSeconds);
                SfxCmd.Play(AttackSfx);
                var bite = rest - new Vector2(side * 90f, 0f);
                await DanmakuTunnelerPattern.Animate(enemy, LungeSeconds, t => actor?.Place(rest.Lerp(bite, EaseOut(t)), 1f, facingRight, 3));
                flash = 1f;
                warning.QueueRedraw();
                await DanmakuTunnelerPattern.ContactAsync(field, enemy, zone, damage, 3, ContactSeconds, ellipse: false);
                warning.Hide();
                await DanmakuTunnelerPattern.Animate(enemy, RecoverSeconds, t => actor?.Place(bite.Lerp(rest, EaseOut(t)), 1f, facingRight, 3));

                var exit = round == 2 && actor != null ? actor.HomePosition : outside;
                await DanmakuTunnelerPattern.Animate(enemy, 0.39f, t => actor?.Place(rest.Lerp(exit, EaseOut(t)), 1f, facingRight, 3));
            }
        }
        catch (OperationCanceledException) when (!enemy.Creature.IsAlive)
        {
            // A counterattack can kill the attacker while the arena is still open.
        }
        finally
        {
            if (GodotObject.IsInstanceValid(warning))
            {
                warning.Hide();
                warning.QueueFree();
            }

            if (field.SimulationGeneration == generation)
                field.EndSimulation();
        }
    }

    private static float EaseOut(float t) => 1f - (1f - t) * (1f - t);

    private static void ThrowDirt(DanmakuBulletField field, MonsterModel enemy, int damage, Random random, float edge, float y, int side, int index)
    {
        var large = index % 3 == 1;
        var size = large ? new Vector2(24f, 22f) : new Vector2(15f, 13f);
        var hitbox = size * 0.76f;
        var start = new Vector2(edge + side * 16f, y + 18f);
        var speed = Mathf.Lerp(235f, 357f, random.NextSingle());
        var lift = Mathf.Lerp(-218f, -103f, random.NextSingle());
        field.Spawn(new DanmakuBullet
        {
            TypeId = "tunneler_dirt",
            Position = start - hitbox * 0.5f,
            Velocity = new Vector2(-side * speed, lift),
            Acceleration = new Vector2(0f, 410f),
            VisualSize = size,
            HitboxSize = hitbox,
            TexturePath = string.Empty,
            TextureOverride = DanmakuTunnelerVisuals.Chunk(large),
            Damage = damage,
            GrazePoints = 2,
        }, enemy, "tunneler.bite.dirt");
    }
}
