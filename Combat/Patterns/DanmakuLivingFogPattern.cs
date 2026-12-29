using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using MegaCrit.Sts2.Core.Runs;
using static BBT_STR.Combat.Patterns.LivingFogPlan;

namespace BBT_STR.Combat.Patterns;

internal static class DanmakuLivingFogPattern
{
    internal const string Sound = "event:/sfx/enemy/enemy_attacks/living_fog/living_fog_";

    internal static Task BreathAsync(MonsterModel enemy, int damage) => Run(enemy, damage, Breath);
    internal static Task BloatAsync(MonsterModel enemy, int damage) => Run(enemy, damage, Bloat);
    internal static Task BlastAsync(MonsterModel enemy, int damage) => Run(enemy, damage, Blast);
    internal static Task RamAsync(MonsterModel enemy, int damage) => Run(enemy, damage, Ram);

    private static Task Run(MonsterModel enemy, int damage, int move) =>
        DanmakuArenaHost.Arena is { } arena
            ? new LivingFogCast(arena, enemy, damage, move).PlayAsync() : Task.CompletedTask;
}

internal sealed partial class LivingFogCast
{
    private const float BreathRelease = 1.60f;
    private const float ImpactTime = 1.10f;
    private const float RamRunUp = 177f;
    private const float BreathRadius = 15f;
    private const float Step = LivingFogFlight.StepSeconds;
    private readonly DanmakuArena _arena;
    private readonly DanmakuBulletField _field;
    private readonly MonsterModel _enemy;
    private readonly int _damage;
    private readonly Vector2 _size;
    private readonly int _move;
    private readonly Vent _vent;
    private readonly Random _debris;
    private readonly List<DanmakuBullet> _hazards = [];
    private readonly List<Shot> _shots = [];
    private readonly Node2D _art = new() { Name = "LivingFogAttack", ZIndex = 1 };
    private LivingFogVeil _veil = null!;
    private LivingFogActor? _actor;
    private Rect2? _heart;
    private Vector2 _aim;
    private int _tick;
    private int _launched;
    private float _bulge;
    private bool _locked;
    private bool _triggered;
    private DanmakuBullet? _contact;
    private float _burstAt = -1f;
    private float Time => _tick * Step;
    private Vector2 Corner => _size - Vector2.One * 5f;
    private Vector2 Impact => new(_size.X, _aim.Y);
    private Vector2 Focus => _heart?.GetCenter() ?? _size * .5f;
    private float Release => _move == Blast ? 2.10f : 1f;

    private sealed record Shot(LivingFogFlight Flight, DanmakuBullet Hitbox, int Lane);

    internal LivingFogCast(DanmakuArena arena, MonsterModel enemy, int damage, int move)
    {
        _arena = arena;
        _field = arena.BulletField;
        _size = arena.BulletCoordinateBounds.Size;
        _enemy = enemy;
        _damage = damage;
        _move = move;
        _vent = ChooseVent(DanmakuPatternRandom.Create("living-fog.wall"), _size);
        _debris = DanmakuPatternRandom.Create("living-fog.ash");
    }

    internal async Task PlayAsync()
    {
        _field.BeginSimulation(_enemy, _arena.LocalSoul);
        var generation = _field.SimulationGeneration;
        try
        {
            _veil = LivingFogVeil.Join(_arena, _move == Breath);
            _arena.Interior.AddChild(_art);
            _art.Draw += Draw;
            if (_move is Breath or Ram)
                _actor = LivingFogActor.Capture(_enemy, _arena.Interior, _move == Ram);
            SampleHeart();
            _aim = Focus;
            _veil.Update(0f, Focus);
            var elapsed = 0d;
            while (Alive(generation))
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                if (!Alive(generation)) break;
                if (DanmakuDeathPresentationGate.IsBlocking ||
                    (!DanmakuBulletResolveAction.UsesActionQueue && RunManager.Instance?.IsPaused == true)) continue;
                elapsed += dt;
                SampleHeart();
                while (Time + Step <= elapsed)
                {
                    _tick++;
                    switch (_move)
                    {
                        case Breath: Blow(); break;
                        case Ram: Dive(); break;
                        default: Fire(); break;
                    }
                }
                _veil.Update(Time, Focus);
                _art.QueueRedraw();
                if (Finished()) break;
            }
        }
        finally
        {
            _actor?.Dispose();
            if (GodotObject.IsInstanceValid(_art))
            {
                _art.Draw -= Draw;
                _art.QueueFree();
            }
            _veil?.Leave();
            if (_field.SimulationGeneration == generation)
            {
                _field.RemoveBulletsWhere(_hazards.Contains);
                _field.EndSimulation();
            }
        }
    }

    private bool Alive(int generation) => DanmakuArenaHost.IsCurrentArena(_arena)
        && _field.IsSimulationLive(generation) && _enemy.Creature.IsAlive
        && _enemy.CombatState?.Players.Any(p => p.Creature.IsAlive) == true;

    private void SampleHeart()
    {
        var soul = _arena.LocalSoul?.ActiveHalf;
        _heart = soul is { ParticipatesInDanmaku: true } && GodotObject.IsInstanceValid(soul.Node)
            ? _field.SoulRectInField(soul) : null;
    }

    private bool Finished() => _move switch
    {
        Breath => Time >= 4.2f,
        Ram => Time >= 2.55f,
        Blast => _burstAt >= 0f && Time >= _burstAt + 1.44f || Time >= 7f,
        _ => Time >= 3.45f && _shots.Count == 0 || Time >= 5.2f
    };

    private void Blow()
    {
        if (!_triggered && Time >= .35f)
        {
            _triggered = true;
            _actor?.Trigger("Cast");
        }
        var dock = Mathf.SmoothStep(0f, .68f, Time) * (1f - Mathf.SmoothStep(3.21f, 4.12f, Time));
        if (_actor != null)
            _actor.Pose(_actor.Start.Lerp(Corner, dock), dock, Vector2.One);

        var age = Time - BreathRelease;
        if (age < 0f) return;
        _veil.Fill(Mathf.Clamp(age / 1.93f, 0f, 1f));
        if (_contact == null)
        {
            SfxCmd.Play(DanmakuLivingFogPattern.Sound + "attack_blow");
            _contact = Hazard("breath", 0, Corner, BreathRadius);
        }
        if (_contact != null)
        {
            var head = BreathHead(age);
            _contact.Position = head - _contact.HitboxSize * .5f;
            if (head.X < -BreathRadius) _contact.Consumed = true;
        }
    }

    private Vector2 BreathHead(float age) => Corner - Vector2.One.Normalized() * (age * 183f);

    private void Dive()
    {
        if (Time < ImpactTime)
        {
            if (!_locked)
            {
                _aim = Focus.Clamp(Vector2.One * 25f, _size - Vector2.One * 25f);
                _locked = Time >= .31f;
            }
            if (!_triggered && Time >= .51f)
            {
                _triggered = true;
                DanmakuCombatSounds.PlayAlert();
            }
            var p = Mathf.SmoothStep(.02f, .62f, Time);
            var dive = Mathf.Clamp((Time - .62f) / (ImpactTime - .62f), 0f, 1f);
            var start = _actor?.Start ?? Impact + Vector2.Right * 215f;
            var windup = start.Lerp(Impact + Vector2.Right * RamRunUp, p);
            var squeeze = .24f * Mathf.SmoothStep(.3f, .62f, Time) * (1f - Mathf.SmoothStep(0f, .32f, dive));
            var stretch = 1f + .4f * dive - squeeze;
            _actor?.Pose(windup.Lerp(Impact, dive * dive), p, new Vector2(stretch, 1f / stretch));
            return;
        }

        if (_burstAt < 0f)
        {
            _actor?.Pose(Impact, 1f, Vector2.One);
            _actor?.Trigger("ExplodeTrigger");
            _contact = Hazard("ram", 0, Impact, RamRadius);
            Explode(Impact, RamRadius, Vector2.Left * (2f * RamRunUp / (ImpactTime - .62f)));
        }
        ExpireBlast();
    }

    private void Fire()
    {
        var heavy = _move == Blast;
        var until = Release - Time;
        var count = heavy ? 1 : SmallCount;
        var swell = Mathf.SmoothStep(0f, .97f, 1f - until);
        var release = Mathf.SmoothStep(heavy ? 0f : .40f, heavy ? .34f : .74f, -until);
        _bulge = swell * (1f - release) * (1f + .06f * Mathf.Sin(Time * 16f));
        _veil.Swell(_vent, _bulge);
        if (!_locked && until <= .53f)
        {
            _aim = Focus;
            _locked = true;
            DanmakuCombatSounds.PlayAlert();
        }
        if (!_triggered && until <= .49f)
        {
            _triggered = true;
            if (_enemy is LivingFog)
                NCombatRoom.Instance?.GetCreatureNode(_enemy.Creature)?.SetAnimationTrigger("Attack");
        }
        if (_launched < count && -until >= _launched * (4f / 30f))
        {
            var lane = _launched++;
            if (lane == 0) SfxCmd.Play(DanmakuLivingFogPattern.Sound + "attack_blow");
            var flight = _vent.Launch(lane, heavy, _aim);
            var bullet = Hazard(heavy ? "blast" : "bloat", (uint)lane, flight.Center, flight.Radius);
            if (bullet != null) _shots.Add(new(flight, bullet, lane));
        }

        for (var i = _shots.Count - 1; i >= 0; --i)
        {
            var (flight, bullet, _) = _shots[i];
            var end = flight.Step(_size, _heart);
            bullet.Position = flight.Center - bullet.HitboxSize * .5f;
            if (end == FlightEnd.Flying) continue;
            _shots.RemoveAt(i);
            if (heavy)
            {
                // Expand the same projectile. A point-blank collision and the burst share one hit key.
                _contact = bullet;
                bullet.HitboxSize = Vector2.One * (2f * BlastRadius);
                bullet.Position = flight.Center - bullet.HitboxSize * .5f;
                Explode(flight.Center, BlastRadius, flight.Velocity);
            }
            else bullet.Consumed = true;
        }
        ExpireBlast();
    }

    private void Explode(Vector2 center, float radius, Vector2 velocity)
    {
        _burstAt = Time;
        _veil.Burst(center, radius, velocity, _debris);
        SfxCmd.Play(DanmakuLivingFogPattern.Sound + "explode");
        NGame.Instance?.ScreenShake(ShakeStrength.Weak, ShakeDuration.Short, velocity.Angle() * 180f / Mathf.Pi);
    }

    private void ExpireBlast()
    {
        if (_burstAt >= 0 && Time - _burstAt >= .15f && _contact != null) _contact.Consumed = true;
    }

    private DanmakuBullet? Hazard(string site, uint index, Vector2 center, float radius)
    {
        var size = Vector2.One * (radius * 2f);
        var name = "living_fog." + site;
        var hit = _field.SpawnAt(new DanmakuBullet
        {
            TypeId = name, Position = center - size * .5f, VisualSize = size, HitboxSize = size,
            EllipticalHitbox = true, Velocity = Vector2.Zero, TexturePath = string.Empty,
            Damage = _damage, GrazePoints = _move == Bloat ? 0f : 2f, Indestructible = true
        }, _enemy, name, index);
        if (hit != null) _hazards.Add(hit);
        return hit;
    }
}
