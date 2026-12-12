using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// 出击：缩到约 38% 后贴着绿边外沿飙车，急刹预览，直线切穿两刀，撞壁崩出碎土。
/// 不改战斗框尺寸和倾角。
/// </summary>
internal static class DanmakuSlumberingBeetleRollPattern
{
    internal const int PatternId = 126;
    internal const string BallTypeId = "slumber_ball";
    internal const string ChunkTypeId = "slumber_dirt";

    private const string RollSfx = "event:/sfx/enemy/enemy_attacks/slumbering_beetle/slumbering_beetle_roll";
    private const float EntrySeconds = 0.35f;
    private const float RideSeconds = 0.55f;
    private const float RideAcrossSeconds = 0.78f;
    private const float SkidSeconds = 0.45f;
    private const float CutSeconds = 0.50f;
    private const float ImpactSeconds = 0.12f;
    private const float ReturnSeconds = 0.68f;
    private const float SettleSeconds = 0.40f;
    private const float ChunkLife = 1.05f;

    internal static Task RunAsync(MonsterModel enemy, int damage) => new Roll(enemy, damage).RunAsync();

    private sealed class Roll
    {
        private readonly MonsterModel _enemy;
        private readonly int _damage;
        private readonly List<(DanmakuBullet Bullet, float Age)> _chunks = [];
        private DanmakuBulletField _field = null!;
        private DanmakuSlumberingBeetleFx _fx = null!;
        private DanmakuSlumberingBeetleBall? _ball;
        private DanmakuBullet? _ballBullet;
        private Vector2 _box;
        private Vector2[] _polygon = [];
        private float _spin;
        private int _generation;
        private int _ordinal;

        internal Roll(MonsterModel enemy, int damage)
        {
            _enemy = enemy;
            _damage = damage;
        }

        internal async Task RunAsync()
        {
            if (DanmakuArenaHost.Arena is not { } arena)
                return;

            _field = arena.BulletField;
            _field.BeginSimulation(_enemy, arena.LocalSoul);
            _generation = _field.SimulationGeneration;
            try
            {
                _box = arena.BulletCoordinateBounds.Size;
                _polygon = PlayablePolygon(arena, _box);
                var random = DanmakuPatternRandom.Create("slumber.roll");
                var plan = DanmakuSlumberingBeetlePlan.PlanCuts(_polygon, _box, random);
                _fx = new DanmakuSlumberingBeetleFx(_chunks);
                arena.Interior.AddChild(_fx.Node);
                arena.Interior.MoveChild(_fx.Node, _field.Node.GetIndex());
                _ball = DanmakuSlumberingBeetleBall.TryCreate(arena.Interior, _enemy);
                var home = _ball?.HomeCenter ?? new Vector2(_box.X + 90f, _box.Y * 0.42f);
                var launchDistance = DanmakuSlumberingBeetlePlan.NearestPerimeterDistance(_box, home);
                var launchPoint = DanmakuSlumberingBeetlePlan.PointOnPerimeter(_box, launchDistance);
                if (!await Fly(home, launchPoint))
                    return;
                if (!await Ride(launchDistance, plan.First.EntryDistance, RideSeconds))
                    return;
                if (!await Skid(plan.First))
                    return;
                if (!await Cut(plan.First))
                    return;
                if (!await Ride(plan.First.ExitDistance, plan.Second.EntryDistance, RideAcrossSeconds))
                    return;
                if (!await Skid(plan.Second))
                    return;
                if (!await Cut(plan.Second))
                    return;
                if (!await ReturnHome(plan.Second.ExitDistance, home))
                    return;

                _ball?.Dispose();
                _ball = null;
                _fx.HideBall();
                await Play(SettleSeconds);
            }
            catch (OperationCanceledException) when (!_enemy.Creature.IsAlive)
            {
            }
            finally
            {
                Cleanup();
            }
        }

        private async Task<bool> Fly(Vector2 from, Vector2 to) =>
            await Play(EntrySeconds, (t, _) =>
            {
                var eased = DanmakuSlumberingBeetlePlan.Smooth(t);
                var arc = 45f * Mathf.Sin(t * Mathf.Pi);
                Pose(from.Lerp(to, eased) + Vector2.Up * arc, eased, -t * Mathf.Pi);
            });

        private async Task<bool> Ride(float fromDistance, float toDistance, float seconds)
        {
            var perimeter = DanmakuSlumberingBeetlePlan.PerimeterLength(_box);
            var clockwise = DanmakuSlumberingBeetlePlan.ChooseClockwise(fromDistance, toDistance, perimeter);
            // Adjacent docks still get a visible run-up and the full warning cadence.
            if (DanmakuSlumberingBeetlePlan.ArcLength(fromDistance, toDistance, clockwise, perimeter) < 160f)
                clockwise = !clockwise;
            var length = DanmakuSlumberingBeetlePlan.ArcLength(fromDistance, toDistance, clockwise, perimeter);
            if (length < 0.01f)
                length = perimeter;
            var startSpin = _spin;
            return await Play(seconds, (t, _) =>
            {
                var path = (clockwise ? length : -length) * Mathf.Lerp(t, DanmakuSlumberingBeetlePlan.Smooth(t), 0.38f);
                var point = DanmakuSlumberingBeetlePlan.PointOnPerimeter(_box, fromDistance + path);
                Pose(point, 1f, startSpin + path / 60f);
            });
        }

        private async Task<bool> Skid(DanmakuSlumberingBeetlePlan.Cut cut)
        {
            SfxCmd.Play(RollSfx);
            var point = cut.From;
            var into = (cut.To - cut.From).Normalized();
            var segment = DanmakuSlumberingBeetlePlan.InteriorSegment(cut, _box);
            var nextMud = 0.08f;
            var startSpin = _spin;
            var sign = cut.Positive ? 1f : -1f;
            var ok = await Play(SkidSeconds, (t, _) =>
            {
                var slip = 6f * Mathf.Sin(t * Mathf.Pi) + 1.5f * Mathf.Sin(t * Mathf.Tau * 5f);
                Pose(point - into * slip, 1f, startSpin + sign * (4f * t + 6f * t * t), t);
                _fx.Preview(segment.Start, segment.End, t);
                if (t < nextMud)
                    return;
                nextMud += 0.2f;
                _fx.Spew(point + into * 58f, into);
            });
            _fx.ClearPreview();
            return ok;
        }

        private async Task<bool> Cut(DanmakuSlumberingBeetlePlan.Cut cut)
        {
            _fx.ClearPreview();
            var from = cut.From;
            var to = cut.To;
            var travel = Mathf.Max(1f, from.DistanceTo(to));
            var cursor = 0f;
            var spawned = false;
            var startSpin = _spin;
            var ok = await Play(CutSeconds, (t, _) =>
            {
                var point = from.Lerp(to, t);
                Pose(point, 1f, startSpin + (cut.Positive ? 1f : -1f) * travel * t / 54f, 1f - Mathf.Min(t * 5f, 1f));
                if (!spawned)
                {
                    _ballBullet = SpawnBall(point);
                    spawned = true;
                }
                else if (_ballBullet is { Consumed: false })
                {
                    _ballBullet.Position = point - Vector2.One * DanmakuSlumberingBeetlePlan.CollisionRadius;
                }

                var distance = travel * t;
                while (cursor + 24f <= distance)
                {
                    var start = from.Lerp(to, cursor / travel);
                    var end = from.Lerp(to, (cursor + 24f) / travel);
                    if (InBox(start) || InBox(end))
                        _fx.Stamp(start, end, cursor);
                    cursor += 24f;
                }
            });

            if (_ballBullet != null)
                _ballBullet.Consumed = true;
            _ballBullet = null;
            if (!ok)
                return false;

            NGame.Instance?.ScreenShake(ShakeStrength.Weak, ShakeDuration.Short, 70f);
            SpawnChunks(cut);
            var inward = DanmakuSlumberingBeetlePlan.Inward(cut);
            var hitSpin = _spin;
            return await Play(ImpactSeconds, (t, _) =>
                Pose(to - inward * (10f * Mathf.Sin(t * Mathf.Pi)), 1f, hitSpin + (cut.Positive ? t : -t), 1f - t));
        }

        private async Task<bool> ReturnHome(float exitDistance, Vector2 home)
        {
            var perimeter = DanmakuSlumberingBeetlePlan.PerimeterLength(_box);
            var dock = DanmakuSlumberingBeetlePlan.NearestPerimeterDistance(_box, home);
            var clockwise = DanmakuSlumberingBeetlePlan.ChooseClockwise(exitDistance, dock, perimeter);
            var dockPoint = DanmakuSlumberingBeetlePlan.PointOnPerimeter(_box, dock);
            var ride = ReturnSeconds * 0.55f;
            var startSpin = _spin;
            var length = DanmakuSlumberingBeetlePlan.ArcLength(exitDistance, dock, clockwise, perimeter);
            var rode = length >= 12f;
            if (rode && !await Play(ride, (t, _) =>
                {
                    var eased = DanmakuSlumberingBeetlePlan.Smooth(t);
                    var point = DanmakuSlumberingBeetlePlan.ArcPoint(
                        _box, exitDistance, dock, clockwise, eased);
                    Pose(point, 1f, startSpin + (clockwise ? length : -length) * eased / 60f);
                }))
                return false;

            var returnSpin = _spin;
            return await Play(rode ? ReturnSeconds - ride : ReturnSeconds, (t, _) =>
            {
                var eased = DanmakuSlumberingBeetlePlan.Smooth(t);
                var arc = 55f * Mathf.Sin(t * Mathf.Pi);
                Pose(dockPoint.Lerp(home, eased) + Vector2.Up * arc, 1f - eased, returnSpin + Mathf.Pi * t);
            });
        }

        private void Pose(Vector2 point, float curled, float spin, float flash = 0f)
        {
            _spin = spin;
            var visible = _ball?.Place(point, curled, spin, flash) ?? false;
            _fx.NoteBall(point, spin, curled, flash, !visible);
        }

        private DanmakuBullet? SpawnBall(Vector2 center)
        {
            var size = Vector2.One * DanmakuSlumberingBeetlePlan.CollisionDiameter;
            return _field.SpawnAt(new DanmakuBullet
            {
                TypeId = BallTypeId,
                Position = center - size * 0.5f,
                Velocity = Vector2.Zero,
                VisualSize = size,
                HitboxSize = size,
                TexturePath = string.Empty,
                EllipticalHitbox = true,
                Indestructible = true,
                GrazePoints = DanmakuSlumberingBeetlePlan.BallGraze,
                Damage = _damage,
                CullMargin = 180f,
            }, _enemy, "slumber.ball", (uint)_ordinal++);
        }

        private void SpawnChunks(DanmakuSlumberingBeetlePlan.Cut cut)
        {
            // Silk can take another bite between the two cuts. Re-read the wall
            // at contact without changing the trajectory we already advertised.
            var wall = DanmakuBowlbugBiteBox.TryGetActivePolygon(_enemy.CombatState) ?? _polygon;
            var origin = DanmakuSlumberingBeetlePlan.ChunkOrigin(wall, _box, cut);
            var inward = DanmakuSlumberingBeetlePlan.Inward(cut);
            float[] angles = [-0.48f, 0f, 0.48f];
            float[] speeds = [78f, 96f, 84f];
            var size = new Vector2(26f, 26f);
            _fx.Impact(origin, inward);
            for (var i = 0; i < 3; i++)
            {
                var bullet = _field.SpawnAt(new DanmakuBullet
                {
                    TypeId = ChunkTypeId,
                    Position = origin - size * 0.5f,
                    Velocity = inward.Rotated(angles[i]) * speeds[i],
                    VisualSize = size,
                    HitboxSize = size,
                    TexturePath = string.Empty,
                    EllipticalHitbox = true,
                    Indestructible = false,
                    GrazePoints = DanmakuSlumberingBeetlePlan.ChunkGraze,
                    Damage = _damage,
                    CullMargin = 48f,
                }, _enemy, "slumber.chunk", (uint)_ordinal++);
                if (bullet != null)
                    _chunks.Add((bullet, 0f));
            }
        }

        private async Task<bool> Play(float seconds, Action<float, float>? frame = null)
        {
            var elapsed = 0f;
            var dt = 0f;
            while (_enemy.Creature.IsAlive && _field.SimulationGeneration == _generation)
            {
                DanmakuPhase.ThrowIfWorkCancelled();
                var t = seconds <= 0.0001f ? 1f : Mathf.Min(elapsed / seconds, 1f);
                Tick(dt);
                frame?.Invoke(t, dt);
                if (elapsed >= seconds)
                    return true;

                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                elapsed += dt;
            }

            return false;
        }

        private void Tick(float dt)
        {
            _fx.Surface.Fit(DanmakuBowlbugBiteBox.TryGetActivePolygon(_enemy.CombatState));
            _fx.Tick(dt);
            for (var i = _chunks.Count - 1; i >= 0; i--)
            {
                var (bullet, age) = _chunks[i];
                age += dt;
                if (age < ChunkLife && !bullet.Consumed)
                {
                    _chunks[i] = (bullet, age);
                    continue;
                }

                bullet.Consumed = true;
                _chunks.RemoveAt(i);
            }
        }

        private bool InBox(Vector2 point) =>
            point.X >= 0f && point.Y >= 0f && point.X <= _box.X && point.Y <= _box.Y;

        private void Cleanup()
        {
            if (_ballBullet != null)
                _ballBullet.Consumed = true;
            foreach (var (bullet, _) in _chunks)
                bullet.Consumed = true;
            _field.RemoveBulletsWhere(data =>
                data.DamageSource == _enemy && (data.TypeId == BallTypeId || data.TypeId == ChunkTypeId));
            _ball?.Dispose();
            _ball = null;
            _fx?.Dispose();
            if (_field.SimulationGeneration == _generation)
                _field.EndSimulation();
        }

        private static Vector2[] PlayablePolygon(DanmakuArena arena, Vector2 box)
        {
            foreach (var soul in arena.Souls)
            {
                if (soul.PlayablePolygon is { Length: >= 3 } polygon)
                    return [.. polygon];
            }

            return DanmakuSlumberingBeetlePlan.BoxPolygon(box);
        }
    }
}
