using BBT_STR.Patches;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat.Patterns;

internal static class DanmakuBowlbugHeadbuttPattern
{
    internal const int PatternId = 100;
    private const string HeadbuttSfx = "event:/sfx/enemy/enemy_attacks/workbug_rock/workbug_rock_attack";
    private const string SpitSfx = "event:/sfx/enemy/enemy_attacks/workbug_silk/workbug_silk_spit";
    private static readonly Func<BowlbugRock, Task> Stun = AccessTools.MethodDelegate<Func<BowlbugRock, Task>>(
        AccessTools.Method(typeof(BowlbugRock), "Stun"));

    internal static Task RunAsync(MonsterModel enemy, int damage) =>
        DanmakuArenaHost.Arena is { } arena ? new Sequence(arena, enemy, damage).RunAsync() : Task.CompletedTask;

    private sealed class Sequence(DanmakuArena arena, MonsterModel enemy, int damage)
    {
        private readonly DanmakuBulletField _field = arena.BulletField;
        private readonly HashSet<DanmakuBullet> _bullets = [];
        private readonly HashSet<ulong> _headbuttHits = [];
        private readonly List<Ride> _riders = [];
        private DanmakuBowlbugHeadbuttPlan _plan = null!;
        private DanmakuBowlbugStage _stage = null!;
        private DanmakuBowlbugPuppet? _rock;
        private Random _random = null!;

        private Vector2 RockSeat => _stage.RightPan + new Vector2(-13f, 6f);
        private Vector2 RiderSeat(int i) => RockSeat + new Vector2(-4f + i * 11f, -34f - i * 42f);

        internal async Task RunAsync()
        {
            if (!enemy.Creature.IsAlive)
                return;

            _plan = DanmakuBowlbugHeadbuttPlan.Capture(enemy, damage);
            if (enemy is BowlbugRock)
                BowlbugDanmakuPatches.RecordRiders(enemy.CombatState, _plan.Riders);

            var run = RunManager.Instance?.DebugOnlyGetState();
            var seed = unchecked((int)((run?.Rng.Seed ?? 0UL) ^ (uint)(run?.TotalFloor ?? 0) * 7919u
                ^ (uint)enemy.CombatState.RoundNumber * 104729u ^ (enemy.Creature.CombatId ?? 0u)));
            _random = new Random(seed);
            _field.BeginSimulation(enemy, arena.LocalSoul);
            var generation = _field.SimulationGeneration;
            try
            {
                using var stage = _stage = new DanmakuBowlbugStage(arena, _plan);
                _rock = DanmakuBowlbugPuppet.Capture(enemy, stage.Layer);
                foreach (var rider in _plan.Riders)
                    _riders.Add(new(rider, DanmakuBowlbugPuppet.Capture(rider.Monster, stage.Layer)));

                if (await WeighAsync() && await FlingAsync())
                    await CloseAsync();
            }
            finally
            {
                _rock?.Dispose();
                foreach (var rider in _riders)
                    rider.Puppet?.Dispose();
                if (_field.SimulationGeneration == generation)
                {
                    _field.RemoveBulletsWhere(_bullets.Contains);
                    _field.EndSimulation();
                }
            }
        }

        private async Task<bool> WeighAsync()
        {
            var delta = _plan.Damage - _plan.Block;
            var teeter = _plan.FullBlock ? -Mathf.Clamp(-delta * 0.012f, 0.05f, 0.17f)
                : Mathf.Clamp(delta * 0.023f, 0.022f, 0.18f);
            if (!await AnimateAsync(1.45f, t =>
            {
                _stage.SetWeighing(t, teeter * Smooth(t) + Wobble(t));
                LandOnPan(_rock, RockSeat, Mathf.Clamp((t - 0.32f) / 0.35f, 0f, 1f), 0.72f);
                for (var i = 0; i < _riders.Count; i++)
                    LandOnPan(_riders[i].Puppet, RiderSeat(i), Mathf.Clamp((t - 0.50f - i * 0.16f) / 0.30f, 0f, 1f), 1f);
            }))
                return false;

            DanmakuCombatSounds.PlayGreatShine(1.4f);
            return await AnimateAsync(0.83f, _stage.FocusPebble);
        }

        private float Wobble(float t)
        {
            static float Bounce(float phase) => phase <= 0 ? 0 : Mathf.Sin(phase * 42) * Mathf.Exp(-phase * 12);
            var tilt = _stage.Weights.Count > 0 ? -0.12f * Bounce(t - 0.24f) : 0;
            tilt += 0.22f * Bounce(t - 0.65f);
            for (var i = 0; i < _riders.Count; i++)
                tilt += 0.09f * Bounce(t - 0.79f - i * 0.16f);
            return tilt + Mathf.Sin(t * 49) * 0.013f * t;
        }

        private void LandOnPan(DanmakuBowlbugPuppet? puppet, Vector2 seat, float t, float squash)
        {
            if (puppet == null || t == 0)
                return;
            puppet.Pose(_stage.Layer, Arc(puppet.Home, seat, t, 79f), Smooth(t),
                -Mathf.Sin(Mathf.Pi * t) * 0.20f, Mathf.Lerp(1f, squash, Mathf.Pow(t, 5)));
        }

        private async Task<bool> FlingAsync()
        {
            if (_plan.FullBlock)
                DanmakuCombatSounds.PlayBoltStick();
            else
            {
                SfxCmd.Play(HeadbuttSfx);
                NGame.Instance?.ScreenShake(ShakeStrength.Weak, ShakeDuration.Short, 100f);
            }
            var start = RockSeat;
            var landing = new Vector2(arena.BulletCoordinateBounds.Size.X * 0.72f, arena.BulletCoordinateBounds.Size.Y * 0.78f);
            var weights = _stage.Weights.Select(w => w.Position).ToArray();
            var pebble = _stage.PebblePosition;
            var launch = _plan.FullBlock ? -37f : 35f;
            if (!await AnimateAsync(0.21f, t =>
            {
                _stage.Break(t);
                var jolt = _plan.FullBlock ? Mathf.SmoothStep(0.24f, 1, t) : Mathf.Sin(t * Mathf.Pi * 0.5f);
                for (var i = 0; i < _stage.Weights.Count; i++)
                    _stage.Weights[i].Position = weights[i] - Vector2.Down * (launch * jolt);
                for (var i = 0; i < _riders.Count; i++)
                    _riders[i].Puppet?.Pose(_stage.Layer, RiderSeat(i) + Vector2.Down * (launch * jolt));
                _rock?.Pose(_stage.Layer, start + Vector2.Down * (launch * jolt),
                    angle: (_plan.FullBlock ? 0.45f : -0.28f) * t, squash: Mathf.Lerp(0.72f, 1f, t));
            }))
                return false;

            var flights = new List<Task>();
            var size = arena.BulletCoordinateBounds.Size;
            for (var i = 0; i < _stage.Weights.Count; i++)
            {
                var card = _stage.Weights[i];
                var origin = card.Position;
                if (i >= 8)
                {
                    card.Hide();
                    continue;
                }
                var end = new Vector2(size.X + 30f, 82f + (i % 4) * 60f);
                flights.Add(FlyAsync(enemy, "bowlbug_weight", (uint)i, card, null, origin, end, 74f + (i % 3) * 18f,
                    0.05f + i * 0.15f, 1.43f, new(18f, 25f), damage, 2f, _headbuttHits, 1f, false));
            }
            for (var i = 0; i < 9; i++)
            {
                var x = (0.10f + (i % 5) * 0.18f + _random.NextSingle() * 0.08f) * size.X;
                flights.Add(FlyAsync(enemy, "bowlbug_dirt", (uint)i, null, _stage.Stone, pebble, new Vector2(x, size.Y + 22f),
                    78f + _random.NextSingle() * 45f, 0.14f + i * 0.19f, 1.08f + _random.NextSingle() * 0.25f,
                    new(13f, 10f), damage, 1f, _headbuttHits, 1f, true));
            }
            for (var i = 0; i < _riders.Count; i++)
                flights.Add(FlingRiderAsync(_riders[i], i, size));

            flights.Add(AnimateAsync(3.35f, t =>
            {
                var fall = Mathf.Min(t * 2.5f, 1f);
                var from = start + Vector2.Down * (_plan.FullBlock ? -37f : 35f);
                _rock?.Pose(_stage.Layer, Arc(from, landing, fall, 115f), angle: fall * Mathf.Tau,
                    squash: 1f - 0.21f * Mathf.Pow(fall, 9));
            }));
            await Task.WhenAll(flights);
            return enemy.Creature.IsAlive;
        }

        private async Task FlingRiderAsync(Ride ride, int index, Vector2 size)
        {
            var ally = ride.Rider.Monster;
            if (!ally.Creature.IsAlive)
                return;
            var start = RiderSeat(index) + Vector2.Down * (_plan.FullBlock ? -37 : 35);
            var end = new Vector2(54f + index * 72f, size.Y * (0.78f + index * 0.075f));
            var delay = 0.64f + index * 0.43f;
            var arc = Mathf.Min(92 + index * 10, start.Y * 0.58f);
            const float duration = 1.19f;
            var top = start + Vector2.Up * 22;
            if (!await AnimateAsync(delay, t =>
            {
                ride.Puppet?.Pose(_stage.Layer, start.Lerp(top, Smooth(t)), angle: -t * 0.25f);
                if (ride.Rider.Damage > 0)
                    _stage.Warn(index, top + Vector2.Up * 18, end + Vector2.Up * 18, arc, t);
            }))
                return;
            var attack = ride.Rider.Damage;
            var contact = attack > 0 ? Spawn(ally, "bowlbug_rider", (uint)index, top + Vector2.Up * 18f,
                new Vector2(47f, 26f), attack, 2f, null, true) : null;
            Task extra = Task.CompletedTask;
            if (ally is BowlbugSilk && ride.Rider.Move == "TOXIC_SPIT_MOVE")
                extra = SpitAsync(ally, top, end, size, arc);
            else if (ally is BowlbugSilk && attack > 0)
                extra = FlyAsync(ally, "bowlbug_silk_thread", 0, null, _stage.Drop, top, end + new Vector2(-48f, 42f),
                    20f, 0.96f, 0.86f, new(19f, 12f), attack, 1f, null, 0.9f, true);

            try
            {
                await AnimateAsync(duration, t =>
                {
                    var point = Arc(top, end, t, arc);
                    var angle = -Mathf.Tau * t - 0.25f * (1 - t);
                    // Rotate about the centre of the hit ellipse, not about the feet.
                    var pivot = Vector2.Down * 18;
                    ride.Puppet?.Pose(_stage.Layer, point - pivot + pivot.Rotated(angle), angle: angle);
                    if (contact != null)
                    {
                        contact.Damage = ally.Creature.IsAlive ? attack : 0;
                        contact.Position = point - new Vector2(23.5f, 31f);
                    }
                });
                await extra;
            }
            finally
            {
                if (contact != null)
                    contact.Consumed = true;
            }
        }

        private async Task SpitAsync(MonsterModel ally, Vector2 start, Vector2 end, Vector2 size, float height)
        {
            if (!await AnimateAsync(0.30f) || !ally.Creature.IsAlive)
                return;
            SfxCmd.Play(SpitSfx);
            var origin = Arc(start, end, 0.30f / 1.19f, height);
            var type = DanmakuBulletResolveNetAction.WeakSpitTypeId;
            await Task.WhenAll(
                FlyAsync(ally, type, 0, null, _stage.Drop, origin, new Vector2(size.X * 0.20f, size.Y + 18f),
                    17f, 0f, 1.24f, new(21f, 17f), 0, 1f, null, 1.2f, true),
                FlyAsync(ally, type, 1, null, _stage.Drop, origin, new Vector2(size.X * 0.63f, size.Y + 18f),
                    25f, 0.12f, 1.31f, new(21f, 17f), 0, 1f, null, 1.2f, true));
        }

        private async Task FlyAsync(MonsterModel source, string type, uint ordinal, Node2D? visual, Texture2D? texture,
            Vector2 from, Vector2 to, float height, float delay, float duration, Vector2 hitbox,
            int power, float graze, HashSet<ulong>? hits, float turns, bool destroyable)
        {
            if ((delay > 0 && !await AnimateAsync(delay)) || !source.Creature.IsAlive)
                return;

            var bullet = Spawn(source, type, ordinal, from, hitbox, power, graze, hits, !destroyable);
            if (bullet == null)
                return;
            Line2D? tail = null;
            if (visual == null)
            {
                visual = new Node2D { ZIndex = 5 };
                _stage.Layer.AddChild(visual);
                var weak = type == DanmakuBulletResolveNetAction.WeakSpitTypeId;
                var tint = weak ? new Color("94ff81") : new Color("ffe194");
                var radius = hitbox.X * 0.63f;
                var core = visual;
                core.Draw += () =>
                {
                    core.DrawCircle(Vector2.Zero, radius + 2, new Color("281625"), antialiased: true);
                    core.DrawCircle(Vector2.Zero, radius, tint, antialiased: true);
                    core.DrawCircle(Vector2.Zero, radius - 1.6f, new Color(weak ? "205626" : "56362d"), antialiased: true);
                };
                var sprite = new Sprite2D { Texture = weak ? DanmakuBowlbugSpitPattern.LoadWeakIcon() : texture };
                sprite.Scale = hitbox * (weak ? 1f : 1.07f) / (sprite.Texture?.GetSize() ?? hitbox);
                core.AddChild(sprite);
                if (weak)
                    turns = 0;
                var streak = tail = new Line2D
                {
                    Width = radius * 1.15f,
                    ZIndex = -1,
                    Gradient = new Gradient { Colors = [new Color(tint, 0), new Color(tint, 0.66f)] },
                };
                core.AddChild(streak);
                for (var k = 0; k < 4; k++)
                    streak.AddPoint(Vector2.Zero);
            }
            try
            {
                await AnimateAsync(duration, t =>
                {
                    visual.Visible = !bullet.Consumed;
                    var point = Arc(from, to, t, height);
                    bullet.Position = point - hitbox * 0.5f;
                    visual.Position = point;
                    visual.Rotation = t * turns * Mathf.Tau;
                    if (tail != null)
                        for (var k = 0; k < 4; k++)
                            tail.SetPointPosition(k, (Arc(from, to, Mathf.Max(0, t - (3 - k) * 0.025f), height) - point)
                                .Rotated(-visual.Rotation));
                });
            }
            finally
            {
                bullet.Consumed = true;
                if (GodotObject.IsInstanceValid(visual))
                    visual.Hide();
            }
        }

        private DanmakuBullet? Spawn(MonsterModel source, string type, uint ordinal, Vector2 center, Vector2 size,
            int damage, float graze, HashSet<ulong>? hits, bool indestructible)
        {
            var bullet = _field.SpawnAt(new DanmakuBullet
            {
                TypeId = type,
                Position = center - size * 0.5f,
                Velocity = Vector2.Zero,
                VisualSize = size,
                HitboxSize = size,
                TexturePath = string.Empty,
                EllipticalHitbox = true,
                CullMargin = 180f,
                Damage = damage,
                GrazePoints = graze,
                SharedHitPlayers = hits,
                Indestructible = indestructible,
            }, source, type, ordinal);
            if (bullet != null)
                _bullets.Add(bullet);
            return bullet;
        }

        private async Task CloseAsync()
        {
            var live = _riders.Where(r => r.Rider.Monster.Creature.IsAlive).ToArray();
            var size = arena.BulletCoordinateBounds.Size;
            var landing = size * new Vector2(0.72f, 0.78f);
            if (_plan.FullBlock && enemy is BowlbugRock rock)
            {
                var hitter = live.FirstOrDefault()?.Puppet;
                var card = _stage.Weights.Take(_plan.Cards.Length).FirstOrDefault();
                var head = landing + Vector2.Up * 44f;
                if (!await AnimateAsync(0.45f, t =>
                {
                    var impact = Arc(new Vector2(54f, size.Y * 0.78f), head, t, 102f);
                    if (hitter != null)
                        hitter.Pose(_stage.Layer, impact, angle: Mathf.Tau * t);
                    else if (card != null)
                    {
                        card.Show();
                        card.Position = impact;
                        card.Rotation = Mathf.Tau * t;
                    }
                    else
                        _stage.ShowLoosePebble(impact, Mathf.Tau * t);
                }))
                    return;
                card?.Hide();
                _stage.Break(1f);
                rock.IsOffBalance = true;
                var stun = Stun(rock);
                await Task.WhenAll(stun, AnimateAsync(0.46f, t =>
                {
                    _stage.StunBurst(head, t);
                    _rock?.Pose(_stage.Layer, landing, angle: (1f - t) * Mathf.Sin(t * 36f) * 0.18f);
                }));
                if (!rock.Creature.IsAlive)
                    return;
                if (live.Length == 0 && _rock is { } solo)
                    DanmakuBowlbugRockPosition.Park(rock, solo.Actor, _stage.Layer, landing);
                else
                    await CarryHomeAsync(live, landing);
                return;
            }
            await AnimateAsync(0.54f, t =>
            {
                HopHome(_rock, landing, t);
                for (var i = 0; i < _riders.Count; i++)
                    HopHome(_riders[i].Puppet, new Vector2(54f + i * 72f, size.Y * (0.78f + i * 0.075f)), t);
            });
        }

        private async Task CarryHomeAsync(Ride[] live, Vector2 landing)
        {
            if (_rock == null)
                return;
            await AnimateAsync(0.24f, t =>
            {
                for (var i = 0; i < live.Length; i++)
                {
                    var from = i == 0 ? landing + Vector2.Up * 44 : new Vector2(54 + i * 72, arena.BulletCoordinateBounds.Size.Y * (0.78f + i * 0.075f));
                    live[i].Puppet?.Pose(_stage.Layer, Arc(from, landing + CarrySeat(i, live.Length), Smooth(t), 18));
                }
            });
            await AnimateAsync(0.47f, t =>
            {
                var point = Arc(landing, _rock.Home, t, 53f);
                _rock.Pose(_stage.Layer, point, 1f - t);
                for (var i = 0; i < live.Length; i++)
                    live[i].Puppet?.Pose(_stage.Layer, point + CarrySeat(i, live.Length));
            });
            await AnimateAsync(0.31f, t =>
            {
                for (var i = 0; i < live.Length; i++)
                    HopHome(live[i].Puppet, _rock.Home + CarrySeat(i, live.Length), t);
            });
        }

        private static Vector2 CarrySeat(int i, int count) => new((i - (count - 1) * 0.5f) * 60, 36);

        private void HopHome(DanmakuBowlbugPuppet? puppet, Vector2 from, float t)
        {
            if (puppet != null)
                puppet.Pose(_stage.Layer, Arc(from, puppet.Home, t, 72f), 1f - Smooth(t));
        }

        private async Task<bool> AnimateAsync(float seconds, Action<float>? frame = null)
        {
            var elapsed = 0f;
            while (enemy.Creature.IsAlive)
            {
                DanmakuPhase.ThrowIfWorkCancelled();
                frame?.Invoke(elapsed / seconds);
                if (elapsed >= seconds)
                    return true;
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                elapsed = Mathf.Min(seconds, elapsed + await DanmakuFrameWait.NextClampedDeltaAsync());
            }
            return false;
        }

        private static Vector2 Arc(Vector2 from, Vector2 to, float t, float height) =>
            from.Lerp(to, t) - Vector2.Down * (4f * height * t * (1f - t));

        private static float Smooth(float t) => t * t * (3f - 2f * t);
        private sealed record Ride(DanmakuBowlbugHeadbuttPlan.Rider Rider, DanmakuBowlbugPuppet? Puppet);
    }
}
