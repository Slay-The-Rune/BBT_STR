using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat.Patterns;

/// <summary>尖刺爆破：框心砸地、齐射扎墙、两波沿预警路线拔射。</summary>
internal static partial class DanmakuSpinyToadExplosionPattern
{
    internal const int PatternId = 127;
    internal const string NakedIdleTrigger = "BBT_STR.SpinyToad.NakedIdle";

    private const string SlamTypeId = "spiny_toad_slam";
    private const string ExplosionSound = "event:/sfx/enemy/enemy_attacks/spiny_toad/spiny_toad_explode";
    private const float ImpactSeconds = 0.12f;
    private const float BurstTellSeconds = 0.35f;
    private const float BurstRecoverySeconds = 0.55f;
    private const float WallTellSeconds = 0.50f;
    private const int SpikeCount = 12;
    private static readonly Vector2 SlamSize = new(158f, 76f);
    private static readonly Vector2 ExpandedSize = new(464f, 464f);
    private static readonly Vector2 Squashed = new(1.2f, 0.74f);
    private static readonly Vector2 Stretched = new(0.72f, 1.38f);
    private static readonly Vector2 Splat = new(1.34f, 0.59f);
    private static readonly HashSet<Node2D> SuppressedBodies = [];

    internal static Task RunAsync(MonsterModel enemy, int damage) =>
        DanmakuArenaHost.Arena is { } arena ? new Sequence(arena, enemy, damage).RunAsync() : Task.CompletedTask;

    internal static bool SuppressBurst(Node2D body) => SuppressedBodies.Contains(body);

    internal static void RestoreNakedIdle(SpinyToad toad)
    {
        var actor = NCombatRoom.Instance?.GetCreatureNode(toad.Creature);
        if (actor != null && actor.SpineAnimation.GetCurrentAnimationName() != "idle_naked_loop")
            actor.SetAnimationTrigger(NakedIdleTrigger);
    }

    private sealed class Sequence(DanmakuArena arena, MonsterModel enemy, int damage)
    {
        private readonly DanmakuBulletField _field = arena.BulletField;
        private readonly Vector2 _originalSize = arena.OuterSize;
        private readonly Vector2 _originalOffset = arena.LayoutOffset;
        private readonly Vector2 _arenaCenter = arena.Node.Position + arena.OuterSize * 0.5f;
        private readonly Dictionary<int, DanmakuBullet> _pinned = [];
        private int _generation;
        private Vector2? _lastFrameSize;
        private Presentation _fx = null!;
        private ToadVisual? _toad;

        private Vector2 Center => arena.BulletCoordinateBounds.GetCenter();

        internal async Task RunAsync()
        {
            _field.BeginSimulation(enemy, arena.LocalSoul);
            _generation = _field.SimulationGeneration;
            try
            {
                _fx = new Presentation(arena.Interior);
                _toad = ToadVisual.TryCapture(enemy);
                if (!await JumpToArenaAsync() || !await SlamAsync())
                    return;

                var spikes = PlanSpikes(arena.BulletCoordinateBounds, CreateRandom());
                if (!await BurstAsync(spikes) || !await JumpHomeAsync())
                    return;

                var horizontalCount = spikes.Count(spike => spike.SideWall);
                var balance = horizontalCount < 5 || horizontalCount > 7;
                var first = spikes.Where(spike => InFirstWave(spike, balance)).ToArray();
                var second = spikes.Where(spike => !InFirstWave(spike, balance)).ToArray();
                if (!await AnimateAsync(0.36f) || !await FireWallWaveAsync(first)
                    || !await AnimateAsync(0.05f) || !await FireWallWaveAsync(second))
                    return;

                while (Alive() && _field.AnyUnconsumed(IsOwnHazard))
                {
                    await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                    await DanmakuFrameWait.NextClampedDeltaAsync();
                }

                await AnimateAsync(0.30f, t => Resize(ExpandedSize.Lerp(_originalSize, Smooth(t))));
            }
            finally
            {
                _toad?.Dispose();
                _fx?.Remove();
                var ownsSimulation = _field.SimulationGeneration == _generation;
                if (_lastFrameSize == arena.OuterSize && DanmakuArenaHost.IsAttachedArena(arena)
                    && (ownsSimulation || !_field.IsSimulationActive))
                {
                    var center = arena.Node.Position + arena.OuterSize * 0.5f;
                    arena.SetOuterSizeAroundCenter(_originalSize, center);
                    arena.ApplyLayoutOffset(_originalOffset);
                }

                if (ownsSimulation)
                {
                    _field.RemoveBulletsWhere(IsOwnHazard);
                    _field.EndSimulation();
                }
            }
        }

        private bool IsOwnHazard(DanmakuBullet bullet) => bullet.DamageSource == enemy
            && (bullet.TypeId == SlamTypeId || bullet.TypeId == DanmakuSpinyToadSpike.TypeId);

        private Rng CreateRandom()
        {
            var run = RunManager.Instance?.DebugOnlyGetState();
            var seed = unchecked((run?.Rng.Seed ?? 0UL)
                + (ulong)(run?.TotalFloor ?? 0) * 7919UL
                + (ulong)(enemy.CombatState?.RoundNumber ?? 0) * 104729UL
                + (enemy.Creature.CombatId ?? 0u)
                + (DanmakuBulletNetworkState.PatternEmission?.Sequence ?? 0u) * 65537UL);
            return new Rng(seed, "bbt_str_spiny_toad_explosion");
        }

        private async Task<bool> JumpToArenaAsync()
        {
            if (_toad is { } toad)
                toad.PlaySpikedIdle();

            var home = _toad?.HomeFeet ?? ArenaPoint(Center);
            var top = AboveScreen(home.X);
            if (!await AnimateAsync(0.14f, t => _toad?.Pose(home, Vector2.One.Lerp(Squashed, Smooth(t))))
                || !await AnimateAsync(0.36f, t =>
                    _toad?.Pose(home.Lerp(top, t * t), Squashed.Lerp(Stretched, Mathf.Min(1f, t * 5f)))))
                return false;

            _toad?.Hide();
            _fx.ShowShadow(Center, 0f);
            if (!await AnimateAsync(0.18f, t => _fx.ShowShadow(Center, t * (0.18f / 0.65f))))
                return false;

            const float iconSeconds = 0.47f;
            using (var warning = DanmakuExclamationWarning.TryShow(arena.Interior,
                       new DanmakuExclamationWarning.Spec(Center + Vector2.Up * 60f, iconSeconds)))
            {
                if (!await AnimateAsync(iconSeconds, t =>
                    _fx.ShowShadow(Center, Mathf.Lerp(0.18f / 0.65f, 1f, t)), warning))
                    return false;
            }

            var landing = ArenaPoint(Center);
            var dropStart = AboveScreen(landing.X);
            return await AnimateAsync(0.15f, t =>
                _toad?.Pose(dropStart.Lerp(landing, t * t), Stretched, inArena: 1f));
        }

        private async Task<bool> SlamAsync()
        {
            _toad?.Pose(ArenaPoint(Center), Splat, inArena: 1f);
            DanmakuCombatSounds.PlayPhrogLandImpact();
            NGame.Instance?.ScreenShake(ShakeStrength.Weak, ShakeDuration.Short, 90f);
            var slam = _field.SpawnAt(new DanmakuBullet
            {
                TypeId = SlamTypeId,
                Position = Center - SlamSize * 0.5f,
                Velocity = Vector2.Zero,
                VisualSize = SlamSize,
                HitboxSize = SlamSize,
                TexturePath = string.Empty,
                EllipticalHitbox = true,
                Indestructible = true,
                GrazePoints = 3f,
                Damage = damage,
            }, enemy, "spiny.slam", 0u);

            return await AnimateAsync(0.20f, t =>
            {
                Resize(_originalSize.Lerp(ExpandedSize, 1f - (1f - t) * (1f - t)
                    + Mathf.Sin(Mathf.Pi * t) * (0.24f * t)));
                _toad?.Pose(ArenaPoint(Center), Splat.Lerp(Vector2.One, Smooth(t))
                    + new Vector2(-0.09f, 0.16f) * Mathf.Sin(Mathf.Pi * t), inArena: 1f);
                _fx.Impact(Center, t);
                if (slam != null)
                {
                    slam.Position = Center - SlamSize * 0.5f;
                    slam.Consumed = t >= ImpactSeconds / 0.20f;
                }
            });
        }

        private async Task<bool> BurstAsync(SpikePlan[] spikes)
        {
            _toad?.BeginExplosion();
            _fx.SetRays(spikes.Select(spike => (Center + spike.Outward * 24f, spike.Wall)), wall: false);
            if (!await AnimateAsync(BurstTellSeconds, t =>
            {
                _toad?.PoseExplosion(t, afterBurst: false);
                _fx.PulseRays(t);
            }))
                return false;

            _fx.ClearRays();
            SfxCmd.Play(ExplosionSound);
            foreach (var spike in spikes)
            {
                var origin = Center + spike.Outward * 12f;
                var travel = origin.DistanceTo(spike.Wall) - spike.Size.Y * 0.5f + 2f;
                if (SpawnSpike(spike, origin, spike.Outward, spike.OutSpeed, travel, pins: true) is { } bullet)
                    _pinned.Add(spike.Index, bullet);
            }

            var pinCount = 0;
            var lastTap = -1f;
            return await AnimateAsync(BurstRecoverySeconds, t =>
            {
                _toad?.PoseExplosion(t, afterBurst: true);
                _fx.Puff(Center, t);
                var pinnedNow = _pinned.Values.Count(bullet => bullet.SpinyToadSpike!.IsPinned);
                if (pinnedNow != pinCount && t - lastTap >= 0.10f)
                {
                    DanmakuCombatSounds.PlayBoltStick();
                    (pinCount, lastTap) = (pinnedNow, t);
                }
            });
        }

        private async Task<bool> JumpHomeAsync()
        {
            _fx.ClearPuff();
            _toad?.PlayNakedIdle();
            var landing = ArenaPoint(Center);
            var exit = AboveScreen(landing.X);
            var home = _toad?.HomeFeet ?? landing;
            var entry = AboveScreen(home.X);
            if (!await AnimateAsync(0.09f, t => _toad?.Pose(landing, Vector2.One.Lerp(Squashed, Smooth(t)), inArena: 1f))
                || !await AnimateAsync(0.18f, t =>
                    _toad?.Pose(landing.Lerp(exit, t * t), Squashed.Lerp(Stretched, Mathf.Min(1f, t * 4f)), inArena: 1f))
                || !await AnimateAsync(0.18f, t =>
                    _toad?.Pose(entry.Lerp(home, t * t), Stretched.Lerp(Vector2.One, Mathf.Pow(t, 5f)))))
                return false;

            _toad?.Dispose();
            _toad = null;
            return true;
        }

        private async Task<bool> FireWallWaveAsync(SpikePlan[] wave)
        {
            _fx.SetRays(wave.Select(spike => (spike.PinnedCenter, spike.ReturnTarget)), wall: true);
            DanmakuCombatSounds.PlayAlert();
            if (!await AnimateAsync(WallTellSeconds, t =>
            {
                _fx.PulseRays(t);
                foreach (var spike in wave)
                {
                    if (_pinned.TryGetValue(spike.Index, out var bullet))
                        bullet.SpinyToadSpike!.Warn(t);
                }
            }))
                return false;

            _fx.ClearRays();
            DanmakuCombatSounds.PlayWideSlashLow(1.37f);
            foreach (var spike in wave)
            {
                if (!_pinned.Remove(spike.Index, out var pinned))
                    continue;

                pinned.Consumed = true;
                var direction = (spike.ReturnTarget - spike.PinnedCenter).Normalized();
                SpawnSpike(spike, spike.PinnedCenter, direction, spike.ReturnSpeed, 0f, pins: false);
            }

            return true;
        }

        private DanmakuBullet? SpawnSpike(
            SpikePlan plan, Vector2 origin, Vector2 direction, float speed, float wallDistance, bool pins) =>
            _field.SpawnAt(new DanmakuBullet
            {
                TypeId = DanmakuSpinyToadSpike.TypeId,
                Position = origin - plan.Size * 0.5f,
                Velocity = direction * speed,
                VisualSize = plan.Size,
                HitboxSize = new Vector2(plan.Size.Y * 0.67f, plan.Size.X * 0.50f),
                TexturePath = string.Empty,
                TextureOverride = Presentation.SpikeTexture(plan.Index),
                Damage = damage,
                GrazePoints = 2f,
                Indestructible = true,
                SpinyToadSpike = new DanmakuSpinyToadSpike(origin, direction, speed, wallDistance, pins),
            }, enemy, pins ? "spiny.burst" : "spiny.wall", (uint)plan.Index);

        private void Resize(Vector2 size)
        {
            arena.SetOuterSizeAroundCenter(size, _arenaCenter);
            _lastFrameSize = arena.OuterSize;
        }

        private bool Alive() => enemy.Creature.IsAlive
            && enemy.CombatState?.Players.Any(player => player.Creature.IsAlive) == true
            && DanmakuArenaHost.IsCurrentArena(arena)
            && _field.IsSimulationLive(_generation);

        private async Task<bool> AnimateAsync(
            float seconds, Action<float>? update = null, DanmakuExclamationWarning.ActiveWarning? warning = null)
        {
            var elapsed = 0f;
            while (elapsed < seconds && Alive())
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                var delta = await DanmakuFrameWait.NextClampedDeltaAsync();
                if (!Alive())
                    return false;
                if (DanmakuDeathPresentationGate.IsBlocking)
                    continue;

                delta = Mathf.Min(delta, seconds - elapsed);
                elapsed += delta;
                warning?.Tick(delta);
                update?.Invoke(elapsed / seconds);
            }

            return Alive();
        }

        private Vector2 ArenaPoint(Vector2 point) => arena.Interior.GetGlobalTransform() * point;

        private Vector2 AboveScreen(float x)
        {
            var topLeft = arena.Interior.GetCanvasTransform().AffineInverse() * arena.Interior.GetViewportRect().Position;
            return new Vector2(x, topLeft.Y - 95f);
        }
    }

    private readonly record struct SpikePlan(
        int Index, Vector2 Outward, Vector2 Wall, bool SideWall, Vector2 PinnedCenter, Vector2 ReturnTarget,
        Vector2 Size, float OutSpeed, float ReturnSpeed);

    private static SpikePlan[] PlanSpikes(Rect2 bounds, Rng rng)
    {
        var plans = new SpikePlan[SpikeCount];
        var offset = rng.NextFloat(0f, Mathf.Tau);
        var center = bounds.GetCenter();
        var half = bounds.Size * 0.5f;
        for (var i = 0; i < plans.Length; i++)
        {
            // Keep a 50° opening in each quarter turn and distribute the spokes evenly across paired walls.
            var angle = offset + Mathf.DegToRad(i % 3 * 20f + i / 3 * 90f);
            var direction = Vector2.FromAngle(angle);
            var toX = half.X / Mathf.Abs(direction.X);
            var toY = half.Y / Mathf.Abs(direction.Y);
            var sideWall = toX <= toY;
            var wall = center + direction * Mathf.Min(toX, toY);
            var size = (i % 3) switch
            {
                0 => new Vector2(25f, 58f),
                1 => new Vector2(16f, 40f),
                _ => new Vector2(12f, 46f),
            };
            var pin = wall - direction * (size.Y * 0.5f - 2f);
            var across = center * 2f - wall;
            var stagger = rng.NextFloat(-79f, 79f);
            var target = sideWall
                ? new Vector2(across.X, Mathf.Clamp(across.Y + stagger, bounds.Position.Y + 16f, bounds.End.Y - 16f))
                : new Vector2(Mathf.Clamp(across.X + stagger, bounds.Position.X + 16f, bounds.End.X - 16f), across.Y);
            plans[i] = new SpikePlan(i, direction, wall, sideWall, pin, target, size,
                rng.NextFloat(900f, 1050f), rng.NextFloat(950f, 1150f));
        }

        return plans;
    }

    private static bool InFirstWave(SpikePlan spike, bool balance) =>
        balance ? spike.Index % 2 == 0 : spike.SideWall;

    private static float Smooth(float t) => t * t * (3f - 2f * t);
}
