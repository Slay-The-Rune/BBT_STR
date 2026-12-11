using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;

namespace BBT_STR.Combat.Patterns;

internal static class DanmakuTunnelerFromBelowPattern
{
    internal const int PatternId = 111;

    private const float ChaseSeconds = 1.10f;
    private const float TelegraphSeconds = 0.55f;
    private const float EmergeSeconds = 0.15f;
    private const float ContactSeconds = 0.22f;
    private const float RetreatSeconds = 0.11f;
    private const float GroundFrameScale = 1.4f;
    private const float NearEdgeViewportRatio = 0.93f;
    private const string EmergeSfx = "event:/sfx/enemy/enemy_attacks/burrowing_bug/burrowing_bug_hidden_attack";

    internal static DanmakuArenaOpenConfig OpeningConfig()
    {
        var size = Vector2.One * (DanmakuArena.ArenaSize * GroundFrameScale);
        var viewport = NGame.Instance?.GetViewportRect().Size ?? new Vector2(1920f, 1080f);
        // During the attack, the center foreground is open below the usual hand reserve.
        var handLimit = viewport.Y - DanmakuArena.HandReservedBottomPx - 8f;
        var nearEdge = viewport.Y * NearEdgeViewportRatio;
        var offset = DanmakuArena.ComputeOffsetLeavingBottomGap(viewport, size, handLimit - nearEdge);
        return DanmakuArenaOpenConfig.Custom(size, layoutOffset: offset);
    }

    internal static async Task RunAsync(MonsterModel enemy, int damage)
    {
        if (DanmakuArenaHost.Arena is not { } arena)
            return;

        var bounds = arena.BulletCoordinateBounds;
        var field = arena.BulletField;
        var random = DanmakuPatternRandom.Create("tunneler.below");
        field.BeginSimulation(enemy, arena.LocalSoul);
        var generation = field.SimulationGeneration;

        try
        {
            using var dirt = DanmakuTunnelerVisuals.Create(arena, enemy);
            using var leap = DanmakuTunnelerVisuals.Create(arena, enemy, DanmakuTunnelerVisuals.Presentation.Leap);
            using var ground = new DanmakuTunnelerGround(arena, bounds);
            await DanmakuTunnelerPattern.Animate(enemy, 0.35f, t => ground.SetPerspective(Smooth(t)));
            var position = bounds.Position + new Vector2(bounds.Size.X * 0.5f, bounds.Size.Y * 0.76f);
            var radius = bounds.Size * new Vector2(0.18f, 0.11f);

            for (var round = 0; round < 3; round++)
            {
                var target = DanmakuTunnelerPattern.PickTarget(arena, random);
                var trailAt = 0f;
                var previousTime = 0f;
                await DanmakuTunnelerPattern.Animate(enemy, ChaseSeconds, t =>
                {
                    var dt = (t - previousTime) * ChaseSeconds;
                    previousTime = t;
                    var aim = target == null ? bounds.GetCenter() : Aim(bounds, target);
                    var speed = bounds.Size.X * Mathf.Lerp(0.68f, 1.05f, Mathf.Sin(t * Mathf.Pi));
                    position = position.MoveToward(aim, speed * dt);
                    while (t >= trailAt && trailAt <= 1f)
                    {
                        ground.LeaveTrail(enemy, position, damage);
                        trailAt += 0.065f;
                    }

                    ground.SetMound(position, Mathf.Sin(t * Mathf.Tau * 5f) * 1.6f);
                    ground.Update();
                });

                var chaseEnd = position;
                position = await DanmakuTunnelerAimSync.LockAsync(enemy, bounds, position, PatternId, round);
                var area = new Rect2(position - radius, radius * 2f);
                DanmakuCombatSounds.PlayAlert();
                var linkAt = 0f;
                await DanmakuTunnelerPattern.Animate(enemy, TelegraphSeconds, t =>
                {
                    var mound = chaseEnd.Lerp(position, Mathf.Min(1f, t * 5f));
                    while (linkAt <= 0.22f && t >= linkAt)
                    {
                        ground.LeaveTrail(enemy, mound, damage);
                        linkAt += 0.045f;
                    }

                    ground.SetMound(mound, Mathf.Sin(t * Mathf.Tau * 5f) * Mathf.Lerp(2f, 6f, t), showEyes: t > 0.25f);
                    ground.SetDanger(area, 0.5f + 0.5f * Mathf.Cos(t * Mathf.Tau * 2f));
                    ground.Update();
                });

                ground.HideMound();
                var origin = ground.Project(position);
                var depthScale = ground.ScaleAt(position);
                var depth = ground.DrawDepth(position);
                var strikeSeconds = EmergeSeconds + ContactSeconds + RetreatSeconds;

                // The stock hidden attack exposes the soil and particles but leaves the body underground.
                dirt?.Place(origin, depthScale, faceRight: false, depth - 1);
                dirt?.AnchorBurrowAttack();
                dirt?.Play("hidden_attack", strikeSeconds);
                dirt?.SetVisible(true);
                leap?.PlaceLeap(origin, depthScale, 205f, depth);
                leap?.Play("attack", strikeSeconds);
                leap?.SetVisible(true);
                SfxCmd.Play(EmergeSfx);
                await DanmakuTunnelerPattern.Animate(enemy, EmergeSeconds, t =>
                {
                    leap?.PlaceLeap(origin, depthScale, Mathf.Lerp(205f, 26f, Smooth(t)), depth);
                    ground.Update();
                });

                ground.SetDanger(area, striking: true);
                await DanmakuTunnelerPattern.ContactAsync(field, enemy, area, damage, 4, ContactSeconds, ellipse: false, t =>
                {
                    leap?.PlaceLeap(origin, depthScale, 26f - 44f * Mathf.Sin(t * Mathf.Pi), depth);
                    ground.Update();
                });
                ground.SetDanger(null);
                await DanmakuTunnelerPattern.Animate(enemy, RetreatSeconds, t =>
                {
                    leap?.PlaceLeap(origin, depthScale, Mathf.Lerp(26f, 205f, Smooth(t)), depth);
                    ground.Update();
                });
                leap?.SetVisible(false);
                dirt?.SetVisible(false);
            }

            await DanmakuTunnelerPattern.Animate(enemy, 0.30f, t => ground.SetPerspective(1f - Smooth(t)));
            while (ground.HasTrail)
                await DanmakuTunnelerPattern.Animate(enemy, 0.05f, _ => ground.Update());
        }
        catch (OperationCanceledException) when (!enemy.Creature.IsAlive)
        {
            // A counterattack can kill the attacker while the arena is still open.
        }
        finally
        {
            if (field.SimulationGeneration == generation)
                field.EndSimulation();
        }
    }

    private static float Smooth(float t) => t * t * (3f - 2f * t);

    private static Vector2 Aim(Rect2 bounds, DanmakuSoul soul)
    {
        var lead = (DanmakuSlimeAim.Velocity(soul) * 0.08f).LimitLength(26f);
        return DanmakuSlimeAim.ClampInside(bounds, soul.GetTrailSampleCenter() + lead, 14f);
    }
}
