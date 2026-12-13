using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using static BBT_STR.Combat.Patterns.DanmakuBowlbugCharge;

namespace BBT_STR.Combat.Patterns;

internal static class DanmakuBowlbugHeadbuttPattern
{
    internal const int PatternId = 100;
    private const string HeadbuttSfx = "event:/sfx/enemy/enemy_attacks/workbug_rock/workbug_rock_attack";
    private static readonly Func<BowlbugRock, Task> Stun = AccessTools.MethodDelegate<Func<BowlbugRock, Task>>(
        AccessTools.Method(typeof(BowlbugRock), "Stun"));

    internal static Task RunAsync(MonsterModel enemy, int damage) =>
        DanmakuArenaHost.Arena is { } arena ? new Sequence(arena, enemy, damage).RunAsync() : Task.CompletedTask;

    private sealed class Sequence(DanmakuArena arena, MonsterModel enemy, int damage)
    {
        private readonly DanmakuBulletField _field = arena.BulletField;
        private readonly List<DanmakuBowlbugPuppet> _helpers = [];
        private DanmakuBowlbugStage _stage = null!;
        private DanmakuBowlbugPuppet? _rock;
        private int _generation;
        private Vector2 _feet;
        private float _time;
        private Vector2[]? Polygon => DanmakuBowlbugBiteBox.TryGetActivePolygon(enemy.CombatState);

        internal async Task RunAsync()
        {
            if (!enemy.Creature.IsAlive)
                return;
            var plan = DanmakuBowlbugHeadbuttPlan.Capture(enemy);
            DanmakuBowlbugImpactSync.EnsureNetHandlerRegistered();
            _field.BeginSimulation(enemy, arena.LocalSoul);
            _generation = _field.SimulationGeneration;
            try
            {
                using var stage = _stage = new DanmakuBowlbugStage(arena, plan);
                _rock = DanmakuBowlbugPuppet.Capture(enemy, stage.Layer);
                var silhouettes = DanmakuBowlbugSilhouette.TryCreate(stage.Layer, _rock?.Actor);
                _feet = _rock?.Home ?? arena.Interior.Size + Vector2.Right * 150;
                var random = DanmakuPatternRandom.Create("bowlbug.charge");
                for (var i = 0; i < Dashes; i++)
                {
                    var final = i == Dashes - 1;
                    var target = DanmakuTunnelerPattern.PickTarget(arena, random);
                    var bounds = arena.BulletCoordinateBounds;
                    var aim = target?.GetHitbox().GetCenter() ?? bounds.GetCenter();
                    var rightward = i == 1;
                    var side = rightward ? -1 : 1;
                    var start = new Vector2(rightward ? -82 : bounds.End.X + 82,
                        bounds.Size.Y * (i == 0 ? 0.67f : rightward ? 0.27f : 0.50f));
                    var old = _feet;
                    await Animate(i == 0 ? 0.46f : 0.32f, t =>
                    {
                        var u = Smooth(t);
                        Pose(Arc(old, start + Vector2.Down * 24, u, 52), i == 0 ? u : 1,
                            -side * Mathf.Sin(t * Mathf.Pi) * 0.23f, 1f, rightward);
                    });

                    // Let the last bite settle before locking the height of the break.
                    // The impact must never drop a field out from under another live move.
                    if (final && plan.Helpers.Length > 0)
                    {
                        var stand = _feet;
                        while (!DanmakuPhase.WillHideArenaAfterThisMove)
                        {
                            await Tick();
                            Pose(stand, 1, 0.04f * Mathf.Sin(_time * 12), 0.94f + 0.06f * Mathf.Sin(_time * 14));
                        }
                    }

                    if (target is { ParticipatesInDanmaku: true })
                        aim = target.GetHitbox().GetCenter();
                    aim = await DanmakuTunnelerAimSync.LockAsync(enemy, bounds, aim, PatternId, i);
                    // The last dash always ends in the actual left wall, with a horizontal exit.
                    if (final)
                        start.Y = aim.Y;
                    var direction = final ? Vector2.Left : (aim - start).Normalized();
                    var endX = final ? LeftWall(Polygon, aim.Y) : rightward ? bounds.End.X + 82 : -82;
                    var end = start + direction * ((endX - start.X) / direction.X);
                    var pull = final ? 52f : 22f;
                    var launch = start - direction * pull;
                    var ready = _feet;
                    var duration = final ? 1.08f : 0.53f;
                    var last = 0f;
                    DanmakuOrangeSoulSounds.BeginChargeLoop();
                    try
                    {
                        await Animate(duration, t =>
                        {
                            DanmakuOrangeSoulSounds.SetChargeLoopPitch(t * 10f);
                            DanmakuOrangeSoulSounds.TickChargeLoop((t - last) * duration);
                            last = t;
                            _stage.Charge(start, end, t, final);
                            var shake = Mathf.Sin(t * 87) * t * (final ? 6 : 2);
                            var seat = start.Lerp(launch, t * t) + Vector2.Down * (24 + shake);
                            Pose(ready.Lerp(seat, Mathf.SmoothStep(0, 0.28f, t)), 1,
                                side * t * 0.18f, 1 - t * (final ? 0.45f : 0.25f), rightward);
                            silhouettes?.Pulse(t, final);
                        });
                    }
                    finally
                    {
                        DanmakuOrangeSoulSounds.StopChargeLoop();
                        silhouettes?.Hide();
                    }

                    SfxCmd.Play(HeadbuttSfx);
                    if (final)
                        DanmakuCombatSounds.PlayChargeShotFire();
                    var hit = await Rush(launch, end, rightward, i, final ? 0.23f : 0.43f);
                    _stage.Stop();
                    if (hit.Kind == BowlbugContact.Miss && !final)
                        continue;

                    var wall = hit.Kind == BowlbugContact.Miss;
                    var impact = launch.Lerp(end, hit.Progress);
                    if (hit.Kind == BowlbugContact.Soul)
                    {
                        // Use the original ImbalancedPower result after modifiers and actual block.
                        await ResolveBodyHit(hit);
                        if (enemy is not BowlbugRock { IsOffBalance: true })
                        {
                            await Rebound(impact, direction);
                            return;
                        }
                    }

                    var stun = Task.CompletedTask;
                    if (enemy is BowlbugRock rock)
                    {
                        rock.IsOffBalance = true;
                        stun = Stun(rock);
                    }
                    if (wall)
                        await Shatter(impact);
                    else
                        await Collapse(impact, direction, hit.Kind == BowlbugContact.Card, plan);
                    await stun;
                    return;
                }
            }
            catch (OperationCanceledException) when (!enemy.Creature.IsAlive)
            {
                // A counterattack can interrupt the landing.
            }
            finally
            {
                _rock?.Dispose();
                foreach (var helper in _helpers)
                    helper.Dispose();
                if (_field.SimulationGeneration == _generation)
                    _field.EndSimulation();
            }
        }

        private async Task ResolveBodyHit(DanmakuBowlbugImpact hit)
        {
            var player = enemy.CombatState.Players.FirstOrDefault(p => p.NetId == hit.PlayerId);
            if (player == null || damage <= 0)
                return;

            const string site = "bowlbug.charge";
            var ordinal = (uint)hit.Dash;
            var emission = DanmakuBulletNetworkState.PatternEmission;
            var combat = enemy.CombatState;
            var round = combat.RoundNumber;
            await DanmakuBulletResolveAction.ResolveContactAsync(player.Creature, enemy, damage, site, ordinal,
                reportMiss: true);
            if (!DanmakuBulletResolveAction.UsesActionQueue || emission == null)
                return;

            // The target's client reports even an invulnerable contact. Wait for the same
            // damage action on both machines before branching into recovery or stun.
            var key = emission.Contact(site, ordinal);
            var state = DanmakuBulletNetworkState.For(combat);
            var elapsed = 0f;
            while (!state.HasSettled(key, round, hit.PlayerId))
            {
                elapsed += await Tick();
                if (elapsed > 8f)
                    throw new TimeoutException("No settlement for the rock's headbutt.");
            }
        }

        private async Task Rebound(Vector2 impact, Vector2 direction)
        {
            if (_rock == null) return;
            var at = _feet;
            var back = at - direction * 60;
            _stage.Burst(impact, 0.04f);
            await Animate(0.17f, t =>
            {
                _stage.Burst(impact, 0.04f + 0.45f * t);
                Pose(Arc(at, back, t, 21), 1, -direction.X * 0.28f * t, 0.78f + 0.22f * t, direction.X > 0);
            });
            await Animate(0.41f, t =>
            {
                _stage.Burst(impact, 0.49f + 0.51f * t);
                Pose(Arc(back, _rock.Home, Smooth(t), 60), 1 - Smooth(t), -direction.X * 0.28f * (1 - t));
            });
        }

        private async Task<DanmakuBowlbugImpact> Rush(Vector2 start, Vector2 end, bool rightward, int dash, float seconds)
        {
            var actor = enemy.Creature.CombatId ?? 0;
            var guest = DanmakuBowlbugImpactSync.IsGuest;
            var phase = DanmakuNetworkPhase.Current?.Id ?? default;
            var progress = 0f;
            var elapsed = 0f;
            DanmakuBowlbugImpact? result = null;
            _stage.SampleSouls();
            while (true)
            {
                elapsed += await Tick();
                var t = Mathf.Min(1, elapsed / seconds);
                if (guest)
                {
                    if (!result.HasValue && DanmakuBowlbugImpactSync.TryRead(actor, dash, out var remote))
                        result = remote;
                    if (elapsed > 8f)
                        throw new TimeoutException("No rock charge result from the host.");
                }
                else
                {
                    var hit = _stage.Intercept(start.Lerp(end, progress), start.Lerp(end, t));
                    if (hit.Kind != BowlbugContact.Miss || t >= 1)
                    {
                        var at = hit.Kind == BowlbugContact.Miss ? 1 : Mathf.Lerp(progress, t, hit.T);
                        result = new(phase, actor, dash, at, hit.Kind, hit.Player);
                        DanmakuBowlbugImpactSync.Publish(result.Value);
                    }
                }
                progress = Mathf.Min(t, result?.Progress ?? 1);
                var center = start.Lerp(end, progress);
                _stage.Dash(center);
                Pose(center + Vector2.Down * 24, 1, rightward ? 0.16f : -0.16f, 0.87f, rightward);
                if (result is { } resolved && t >= resolved.Progress)
                    return resolved;
            }
        }

        private async Task Collapse(Vector2 impact, Vector2 direction, bool blocked, DanmakuBowlbugHeadbuttPlan plan)
        {
            if (blocked) DanmakuCombatSounds.PlayPerfectBlock();
            else DanmakuCombatSounds.PlayPhrogLandImpact();
            NGame.Instance?.ScreenShake(ShakeStrength.Weak, ShakeDuration.Short);
            _stage.Burst(impact, 0.05f, blocked);
            var size = arena.Interior.Size;
            var landing = (impact - direction * 49 + Vector2.Down * 76)
                .Clamp(new Vector2(48, 79), size - new Vector2(48, 44));
            var from = _feet;
            await Animate(0.10f);
            await Animate(0.44f, t =>
            {
                _stage.Burst(impact, t, blocked);
                var squash = 1 - 0.47f * Mathf.SmoothStep(0.74f, 1, t);
                var p = Arc(from, landing, t, 52);
                Pose(p, 1, -direction.X * 0.45f * Mathf.Sin(t * Mathf.Pi), squash);
                _stage.Stunned(p + Vector2.Up * (28 + squash * 48), _time);
            });
            await Animate(0.56f, t =>
            {
                Pose(landing, 1, 0, 0.57f + 0.16f * Mathf.Exp(-6 * t) * Mathf.Sin(t * 16));
                _stage.Stunned(landing + Vector2.Up * 54, _time);
            });

            // The other bugs still own their actors while attacking. Do not borrow a
            // moving or squashed pose as a helper's home transform.
            while (plan.Helpers.Length > 0 && !DanmakuPhase.WillHideArenaAfterThisMove)
            {
                await Tick();
                _stage.Stunned(landing + Vector2.Up * 54, _time);
            }
            foreach (var other in plan.Helpers)
                if (other.Creature.IsAlive && DanmakuBowlbugPuppet.Capture(other, _stage.Layer) is { } helper)
                    _helpers.Add(helper);
            if (_rock == null) return;
            _stage.ClearStars();
            if (_helpers.Count == 0 && enemy is BowlbugRock solo)
            {
                // Restore the miniature before calculating the full-size actor's new home.
                var actor = _rock.Actor;
                _rock.Dispose();
                _rock = null;
                DanmakuBowlbugRockPosition.Park(solo, actor, _stage.Layer, landing);
                return;
            }
            await CarryHome(landing);
        }

        private async Task CarryHome(Vector2 landing)
        {
            var home = _rock!.Home;
            Vector2 Seat(int i) => new((i - (_helpers.Count - 1) * 0.5f) * 55, 43);
            await Animate(0.44f, t =>
            {
                for (var i = 0; i < _helpers.Count; i++)
                    _helpers[i].Pose(_stage.Layer, Arc(_helpers[i].Home, landing + Seat(i), Smooth(t), 40), Smooth(t));
                _rock.ShiftHealth(58 * Smooth(t));
            });
            await Animate(0.82f, t =>
            {
                var lift = 12 * Mathf.Abs(Mathf.Sin(t * 4 * Mathf.Pi));
                var center = Arc(landing, home, Smooth(t), 50) - Vector2.Down * lift;
                Pose(center, 1 - Smooth(t), 0.04f * Mathf.Sin(t * 17), 0.57f + 0.43f * t * t);
                for (var i = 0; i < _helpers.Count; i++)
                    _helpers[i].Pose(_stage.Layer, center + Seat(i), angle: 0.10f * Mathf.Sin(t * 22 + i));
                _rock.ShiftHealth(58);
            });
            await Animate(0.33f, t =>
            {
                _rock.ShiftHealth(58 * (1 - Smooth(t)));
                for (var i = 0; i < _helpers.Count; i++)
                    _helpers[i].Pose(_stage.Layer, Arc(home + Seat(i), _helpers[i].Home, Smooth(t), 44), 1 - t);
            });
        }

        private async Task Shatter(Vector2 impact)
        {
            DanmakuCombatSounds.PlayKnightBoxBreak();
            DanmakuCombatSounds.PlaySmashBurst();
            NGame.Instance?.ScreenShake(ShakeStrength.Medium, ShakeDuration.Short, 160f);
            _stage.Burst(impact, 0.035f);
            _stage.DropFrame(Polygon, 0);
            Pose(impact + Vector2.Down * 24, 1, 0, 0.67f);
            // Local hit stop: never pause the network or the scene tree.
            await Animate(0.145f);
            await Animate(1.04f, t =>
            {
                var seconds = t * 1.04f;
                _stage.Burst(impact, Mathf.Min(1, 0.035f + seconds * 2.55f));
                _stage.DropFrame(Polygon, seconds);
                Pose(Throw(impact, seconds) + Vector2.Down * 24, 1, -7.5f * seconds);
            });
            // The next player turn must still have a targetable, stunned monster.
            if (_rock != null)
            {
                var home = _rock.Home;
                var offscreen = _stage.Layer.GetGlobalTransformWithCanvas().AffineInverse() *
                    _stage.Layer.GetViewportRect().End;
                await Animate(0.42f, t =>
                    Pose(home + Vector2.Down * (offscreen.Y + 210 - home.Y) * (1 - Smooth(t)), 1 - t));
            }
        }

        private void Pose(Vector2 feet, float mini, float angle = 0, float squash = 1, bool rightward = false)
        {
            _feet = feet;
            _rock?.Pose(_stage.Layer, feet, mini, angle, squash, rightward);
        }

        private async Task<float> Tick()
        {
            DanmakuPhase.ThrowIfWorkCancelled();
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            DanmakuTunnelerPattern.ThrowIfAttackerDied(enemy);
            if (_field.SimulationGeneration != _generation)
                throw new OperationCanceledException();
            _time += dt;
            _stage.Tick(dt);
            return dt;
        }

        private async Task Animate(float seconds, Action<float>? frame = null)
        {
            var elapsed = 0f;
            frame?.Invoke(0);
            while (elapsed < seconds)
            {
                elapsed = Mathf.Min(seconds, elapsed + await Tick());
                frame?.Invoke(elapsed / seconds);
            }
        }

        private static Vector2 Arc(Vector2 from, Vector2 to, float t, float height) =>
            from.Lerp(to, t) + Vector2.Up * (4f * height * t * (1f - t));

        private static float Smooth(float t) => t * t * (3f - 2f * t);
    }
}
