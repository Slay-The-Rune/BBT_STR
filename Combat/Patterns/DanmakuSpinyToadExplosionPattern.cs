using System.Runtime.CompilerServices;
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

/// <summary>尖刺爆破：框心砸地、两组交错爆刺。墙刺保留到下一轮吐舌。</summary>
internal static partial class DanmakuSpinyToadExplosionPattern
{
    internal const int PatternId = 127;
    internal const string NakedIdleTrigger = "BBT_STR.SpinyToad.NakedIdle";

    private const string SlamTypeId = "spiny_toad_slam";
    private const string ExplosionSound = "event:/sfx/enemy/enemy_attacks/spiny_toad/spiny_toad_explode";
    private const float ImpactSeconds = 0.12f;
    private const float BurstTellSeconds = 0.42f;
    private const float BurstRecoverySeconds = 0.52f;
    private const int SpikesPerWave = 8;
    private const int SpikeCount = 2 * SpikesPerWave;

    // 节点和伤害对象随关框释放。跨回合只保留该只蟾蜍的轨道和锚点。
    private static readonly ConditionalWeakTable<MonsterModel, SpikePlan[]> Pending = new();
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
        private readonly List<DanmakuBullet> _pinned = [];
        private int _generation;
        private Vector2? _lastFrameSize;
        private Presentation _fx = null!;
        private ToadVisual? _toad;

        private Vector2 Center => arena.BulletCoordinateBounds.GetCenter();

        private Vector2 Landing => ArenaPoint(Center + Vector2.Down * (_toad?.HalfHeight ?? 0f));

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

                Pending.AddOrUpdate(enemy, spikes);
                await AnimateAsync(0.16f);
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

            var landing = Landing;
            var dropStart = AboveScreen(landing.X);
            return await AnimateAsync(0.15f, t =>
                _toad?.Pose(dropStart.Lerp(landing, t * t), Stretched, inArena: 1f));
        }

        private async Task<bool> SlamAsync()
        {
            _toad?.Pose(Landing, Splat, inArena: 1f);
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
                _toad?.Pose(Landing, Splat.Lerp(Vector2.One, Smooth(t))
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
            var first = spikes.Where(s => s.Index % 2 == 0).ToArray();
            var second = spikes.Where(s => s.Index % 2 == 1).ToArray();
            _toad?.BeginExplosion();
            for (var i = 0; i < 2; i++)
            {
                var wave = i == 0 ? first : second;
                _fx.SetRays(wave.Select(s => (Center + s.Outward * 15f, s.Wall(arena.BulletCoordinateBounds))),
                    second: i != 0);
                DanmakuCombatSounds.PlayAlert();
                if (!await AnimateAsync(BurstTellSeconds, t =>
                {
                    _toad?.PoseExplosion((i + t) * 0.47f, afterBurst: false);
                    _fx.PulseRays(t);
                }))
                    return false;
            }

            _fx.ClearRays();
            _toad?.ShedFirstSpikes();
            if (!await FireBurstAsync(first, last: false))
                return false;

            return await FireBurstAsync(second, last: true);
        }

        private async Task<bool> FireBurstAsync(SpikePlan[] wave, bool last)
        {
            SfxCmd.Play(ExplosionSound);
            var bounds = arena.BulletCoordinateBounds;
            foreach (var spike in wave)
            {
                var origin = Center + spike.Outward * 12f;
                var travel = origin.DistanceTo(spike.Pin(bounds));
                if (SpawnSpike(_field, enemy, damage, spike, origin, spike.Outward, spike.OutSpeed,
                        travel, "spiny.burst") is { } bullet)
                    _pinned.Add(bullet);
            }

            var pinCount = _pinned.Count(bullet => bullet.SpinyToadSpike!.IsPinned);
            var lastTap = -1f;
            return await AnimateAsync(BurstRecoverySeconds, t =>
            {
                // 原生 explode 会在第 23 帧移除所有刺。先保留背刺，第二次再越过该帧。
                if (last)
                    _toad?.PoseExplosion(t, afterBurst: true);
                else
                    _toad?.PoseExplosion(0.94f - 0.28f * Mathf.Sin(t * Mathf.Pi), afterBurst: false);
                var recoil = Mathf.Sin(Mathf.Pi * Mathf.Min(1f, t * 2.6f));
                _toad?.Pose(Landing, new Vector2(1f + recoil * 0.16f, 1f - recoil * 0.2f), inArena: 1f);
                _fx.Puff(Center, t, last);
                var pinnedNow = _pinned.Count(bullet => bullet.SpinyToadSpike!.IsPinned);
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
            var landing = Landing;
            var exit = AboveScreen(landing.X);
            var home = _toad?.HomeFeet ?? landing;
            var entry = AboveScreen(home.X);
            if (!await AnimateAsync(0.09f, t => _toad?.Pose(landing, Vector2.One.Lerp(Squashed, Smooth(t)), inArena: 1f))
                || !await AnimateAsync(0.36f, t =>
                {
                    Resize(ExpandedSize.Lerp(_originalSize, Smooth(t)));
                    if (t < 0.5f)
                        _toad?.Pose(landing.Lerp(exit, 4f * t * t), Squashed.Lerp(Stretched, Mathf.Min(1f, t * 8f)), inArena: 1f);
                    else
                    {
                        var u = t * 2f - 1f;
                        _toad?.Pose(entry.Lerp(home, u * u), Stretched.Lerp(Vector2.One, Mathf.Pow(u, 5f)));
                    }
                }))
                return false;

            _toad?.Dispose();
            _toad = null;
            return true;
        }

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
        int Index, Vector2 Outward, Vector2 Anchor, Vector2 Target, Vector2 Size, float OutSpeed, float ReturnSpeed)
    {
        internal Vector2 Wall(Rect2 bounds) => bounds.Position + bounds.Size * Anchor;
        internal Vector2 Pin(Rect2 bounds) =>
            Wall(bounds) - DanmakuSpinyToadSpike.PinAxis(bounds, Anchor, Outward) * (Size.Y * 0.5f - 2f);
        internal Vector2 End(Rect2 bounds) => bounds.Position + bounds.Size * Target;
    }

    private static SpikePlan[] PlanSpikes(Rect2 bounds, Rng rng)
    {
        var plans = new SpikePlan[SpikeCount];
        var offset = rng.NextFloat(0f, Mathf.Tau);
        for (var i = 0; i < plans.Length; i++)
        {
            var direction = Vector2.FromAngle(offset + Mathf.Tau * i / SpikeCount);
            var step = direction / bounds.Size;
            var side = Mathf.Abs(step.X) >= Mathf.Abs(step.Y);
            var anchor = Vector2.One * 0.5f + step * (0.5f / Mathf.Max(Mathf.Abs(step.X), Mathf.Abs(step.Y)));
            // 原墙面坐标保持不变，收窄框时不用重新选边。拔刺向对侧错位，避开中心全数交叉。
            var shift = rng.NextFloat(-0.1f, 0.1f);
            var target = side
                ? new Vector2(1f - anchor.X, Mathf.Clamp(anchor.Y + shift, 0.05f, 0.95f))
                : new Vector2(Mathf.Clamp(anchor.X + shift, 0.05f, 0.95f), 1f - anchor.Y);
            var size = (i % 3) switch
            {
                0 => new Vector2(25f, 56f),
                1 => new Vector2(19f, 46f),
                _ => new Vector2(18f, 43f),
            };
            plans[i] = new SpikePlan(i, direction, anchor, target, size, rng.NextFloat(820f, 990f), rng.NextFloat(900f, 1080f));
        }
        return plans;
    }

    private static DanmakuBullet? SpawnSpike(DanmakuBulletField field, MonsterModel enemy, int damage, SpikePlan plan,
        Vector2 origin, Vector2 direction, float speed, float? wallDistance, string site) =>
        field.SpawnAt(new DanmakuBullet
        {
            TypeId = DanmakuSpinyToadSpike.TypeId,
            Position = origin - plan.Size * 0.5f,
            Velocity = direction * speed,
            VisualSize = plan.Size,
            HitboxSize = new Vector2(plan.Size.Y * 0.67f, plan.Size.X * 0.50f),
            TexturePath = string.Empty,
            TextureOverride = Presentation.SpikeTexture(plan.Index),
            Damage = damage,
            GrazePoints = damage > 0 ? 2f : 0f,
            Indestructible = true,
            SpinyToadSpike = new DanmakuSpinyToadSpike(origin, direction, speed,
                wallDistance, plan.Anchor, plan.Index),
        }, enemy, site, (uint)plan.Index);

    internal sealed class WallVolley : IDisposable
    {
        private readonly DanmakuArena _arena;
        private readonly MonsterModel _enemy;
        private readonly int _damage;
        private readonly Dictionary<SpikePlan, DanmakuBullet> _pins = [];
        private readonly Presentation _fx;
        private SpikePlan[] _wave = [];

        internal static WallVolley? Resume(DanmakuArena arena, MonsterModel enemy, int damage)
        {
            if (!Pending.TryGetValue(enemy, out var plans))
                return null;
            Pending.Remove(enemy);
            return new WallVolley(arena, enemy, damage, plans);
        }

        private WallVolley(DanmakuArena arena, MonsterModel enemy, int damage, SpikePlan[] plans)
        {
            _arena = arena;
            _enemy = enemy;
            _damage = damage;
            _fx = new Presentation(arena.Interior);
            foreach (var plan in plans)
            {
                var spike = SpawnSpike(arena.BulletField, enemy, 0, plan, plan.Pin(arena.BulletCoordinateBounds),
                    plan.Outward, 0f, 0f, "spiny.pin");
                if (spike != null)
                    _pins[plan] = spike;
            }
        }

        internal void Warn(int wave)
        {
            var bounds = _arena.BulletCoordinateBounds;
            _wave = _pins.Keys.Where(plan => plan.Index % 2 == wave).ToArray();
            _fx.SetRays(_wave.Select(s => (s.Pin(bounds), s.End(bounds))), second: wave != 0, wall: true);
            DanmakuCombatSounds.PlayAlert();
        }

        internal void Pulse(float progress)
        {
            _fx.PulseRays(progress);
            var bounds = _arena.BulletCoordinateBounds;
            foreach (var plan in _wave)
                _pins[plan].SpinyToadSpike!.Warn(progress, (plan.End(bounds) - plan.Pin(bounds)).Normalized());
        }

        internal void Fire()
        {
            var bounds = _arena.BulletCoordinateBounds;
            _fx.ClearRays();
            DanmakuCombatSounds.PlayWideSlashLow(1.37f);
            foreach (var plan in _wave)
            {
                if (!_pins.Remove(plan, out var pin))
                    continue;
                pin.Consumed = true;
                var start = plan.Pin(bounds);
                var direction = (plan.End(bounds) - start).Normalized();
                SpawnSpike(_arena.BulletField, _enemy, _damage, plan, start, direction, plan.ReturnSpeed,
                    null, "spiny.wall");
            }
        }

        public void Dispose() => _fx.Remove();
    }

    private static float Smooth(float t) => t * t * (3f - 2f * t);
}
