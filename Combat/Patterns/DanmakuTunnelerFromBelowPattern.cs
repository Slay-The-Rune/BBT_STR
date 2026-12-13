using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;

namespace BBT_STR.Combat.Patterns;

internal static class DanmakuTunnelerFromBelowPattern
{
    internal const int PatternId = 111;

    private const float BurrowSpeed = DanmakuSoul.MoveSpeedPxPerSec * 1.85f;
    private const float SettleSeconds = 0.19f;
    private const float TrailSpacing = 26f;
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
                // Reacquire every frame underground. Stop early if any soul crosses the mound.
                var chase = 0f;
                var trail = position;
                var aim = position;
                while (chase < 1.35f)
                {
                    DanmakuTunnelerPattern.ThrowIfAttackerDied(enemy);
                    if (target is not { ParticipatesInDanmaku: true } || !GodotObject.IsInstanceValid(target.Node))
                        target = DanmakuTunnelerPattern.PickTarget(arena, random);
                    var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                    chase += dt;
                    var close = arena.Souls.FirstOrDefault(s => s.ParticipatesInDanmaku
                        && GodotObject.IsInstanceValid(s.Node)
                        && (s.GetTrailSampleCenter() - position).LengthSquared() <= 43f * 43f);
                    if (close != null)
                        target = close;
                    var heart = target?.GetTrailSampleCenter() ?? bounds.GetCenter();
                    var lead = (target?.GetTrailSampleCenterAhead(0.15f) ?? heart) - heart;
                    aim = DanmakuSlimeAim.ClampInside(bounds, heart + lead.LimitLength(39f), 14f);
                    position = position.MoveToward(aim, BurrowSpeed * dt);
                    if (trail.DistanceTo(position) >= TrailSpacing)
                    {
                        ground.LeaveTrail(trail);
                        trail = position;
                    }
                    ground.SetMound(position, Mathf.Sin(chase * 34f) * 2f);
                    ground.Update();
                    if (chase >= 0.17f && (close != null || position.DistanceTo(aim) < 42f))
                        break;
                }

                // Stop following once the warning appears. The marked rectangle is the hitbox.
                var start = position;
                position = await DanmakuTunnelerAimSync.LockAsync(enemy, bounds, aim, PatternId, round);
                var area = new Rect2(position - radius, radius * 2f);
                ground.SetDanger(area);
                DanmakuCombatSounds.PlayAlert();
                await DanmakuTunnelerPattern.Animate(enemy, SettleSeconds, t =>
                {
                    ground.SetMound(start.Lerp(position, Smooth(Mathf.Min(1f, t * 2f))),
                        Mathf.Sin(t * Mathf.Tau * 2f) * 5f, showEyes: true);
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
}
