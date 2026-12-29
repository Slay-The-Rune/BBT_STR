using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class SludgeSpinnerPattern(DanmakuArena arena, MonsterModel enemy, int damage, int pattern)
{
    private const string Sound = "event:/sfx/enemy/enemy_attacks/sludge_spinner/sludge_spinner_attack_";
    private const string Shell = "spinner_shell", Ink = "spinner_ink";
    private readonly DanmakuBulletField _field = arena.BulletField;
    private readonly Vector2 _box = arena.BulletCoordinateBounds.Size;
    private readonly Random _aim = DanmakuPatternRandom.Create("spinner.aim");
    private readonly List<Drop> _drops = [];
    private readonly Node2D _art = new() { Name = "SpinnerWake", ZIndex = 1 };
    private SpinnerActor _actor = null!;
    private DanmakuBullet? _shell;
    private int _generation;
    private float _time;
    private Vector2 _contact;
    private float _hitAt = -10;
    private SpinnerPath.Charge? _line;
    private float _warning;
    private static bool Paused => DanmakuArenaHost.IsOverlayBlocking() || RunManager.Instance?.IsPaused == true
        || StrControlsPanel.IsOpen || DanmakuDeathPresentationGate.IsBlocking;

    internal static Task Run(MonsterModel enemy, int damage, int pattern) =>
        DanmakuArenaHost.Arena is { } arena
            ? new SludgeSpinnerPattern(arena, enemy, damage, pattern).Play()
            : Task.CompletedTask;

    private async Task Play()
    {
        _field.BeginSimulation(enemy, arena.LocalSoul);
        _generation = _field.SimulationGeneration;
        var block = _field.BlockSimulation;
        _field.BlockSimulation = () => Paused || block?.Invoke() == true;
        try
        {
            arena.Interior.AddChild(_art);
            _art.Draw += Draw;
            var clip = new Control { Name = "InkBounds", Size = _box, ClipContents = true,
                MouseFilter = Control.MouseFilterEnum.Ignore };
            _art.AddChild(clip);
            clip.AddChild(_oil);
            _oil.Draw += DrawOil;
            using var actor = _actor = new SpinnerActor(arena.Interior, enemy);
            var home = actor.Home;
            actor.Pose("idle_loop", 0, 0, home, weight: 0);
            bool oil = pattern == SpinnerPath.Oil;
            var stand = oil ? new Vector2(.5f * _box.X, .205f * _box.Y) : new Vector2(_box.X + 64, .5f * _box.Y);
            await Animate(oil ? .59f : .36f, (t, dt) =>
            {
                float mix = SpinnerPath.Smooth(t);
                var arc = Vector2.Up * (oil ? 121 : 38) * MathF.Sin(t * MathF.PI);
                actor.Pose("idle_loop", t * 16, dt, home.Lerp(stand, mix) + arc, -.18f * MathF.Sin(t * MathF.PI), mix);
            });
            if (oil)
                await Spray(stand, null);
            else
            {
                bool rage = pattern == SpinnerPath.Rage;
                SpinnerPath.Charge? previous = null;
                for (int i = 0; i < (rage ? 3 : 1); i++)
                    previous = await Charge(i, previous, rage);
                if (!rage) await Spray(previous!.Value.End, previous);
            }
            var from = actor.Center;
            var angle = actor.Angle;
            _returnStart = _time;
            await Animate(.55f, (t, dt) =>
            {
                float mix = SpinnerPath.Smooth(t);
                actor.Pose("idle_loop", t * 16, dt, from.Lerp(actor.Home, mix)
                    + Vector2.Up * (74 * MathF.Sin(t * MathF.PI)), Mathf.LerpAngle(angle, 0, mix), 1 - mix);
            });
        }
        catch (OperationCanceledException) when (!enemy.Creature.IsAlive || !_field.IsSimulationLive(_generation)) { }
        finally
        {
            if (GodotObject.IsInstanceValid(_art))
            {
                _art.Draw -= Draw;
                _oil.Draw -= DrawOil;
                _art.Hide();
                _art.QueueFree();
            }
            if (_field.IsSimulationLive(_generation))
            {
                _field.BlockSimulation = block;
                _field.RemoveBulletsWhere(b => b.DamageSource == enemy &&
                    b.TypeId is Shell or Ink or DanmakuBulletResolveNetAction.SludgeOilTypeId);
                _field.EndSimulation();
            }
        }
    }

    private async Task<SpinnerPath.Charge> Charge(int index, SpinnerPath.Charge? previous, bool rage)
    {
        var target = DanmakuTunnelerPattern.PickTarget(arena, _aim);
        Vector2 Aim() => target != null && GodotObject.IsInstanceValid(target.Node)
            ? target.GetPlayableClampCenter() : _box / 2;
        SpinnerPath.Charge Plan(Vector2 aim) => previous is { } last
            ? SpinnerPath.Next(_box, last.End, aim) : SpinnerPath.First(_box, aim.Y, rage);
        var start = _actor.Center;
        float angle = _actor.Angle;
        int flashes = 0;
        await Animate(index == 0 ? .52f : .42f, (t, dt) =>
        {
            var run = Plan(Aim());
            float blend = SpinnerPath.Smooth(t);
            float pulse = t * 2;
            if (flashes < 2 && pulse >= flashes)
            {
                DanmakuCombatSounds.PlayAlert();
                flashes++;
            }
            float flash = MathF.Max(0, MathF.Sin(MathF.Tau * pulse));
            _actor.Pose("slam", index == 0 ? t * 6 : 16 - t * 10, dt, start.Lerp(run.Start, blend),
                Mathf.LerpAngle(angle, Vector2.Left.AngleTo(run.Forward), blend), flash: flash);
        });
        var locked = await DanmakuTunnelerAimSync.LockAsync(enemy, arena.BulletCoordinateBounds, Aim(), pattern, index);
        var path = Plan(locked);
        _line = path;
        float turn = Vector2.Left.AngleTo(path.Forward);
        start = _actor.Center;
        angle = _actor.Angle;
        await Animate(rage ? .36f : .43f, (t, dt) =>
        {
            float blend = SpinnerPath.Smooth(t * 2.8f);
            _warning = t;
            _actor.Pose("slam", 6 + t * 3, dt, start.Lerp(path.Start, blend), Mathf.LerpAngle(angle, turn, blend));
        });
        _line = null;
        SfxCmd.Play(Sound + "dash");
        _shell = Spawn(Shell, path.Start, 32, "spinner.charge", index);
        await Animate(path.Duration, (t, dt) =>
        {
            var center = path.At(t);
            _actor.Pose("slam", 9 + 7 * t, dt, center, turn);
            if (_shell != null) _shell.Position = center - _shell.HitboxSize / 2;
        });
        _contact = SpinnerPath.Wall(_box, path);
        _hitAt = _time;
        DanmakuArenaShift.ApplyPunch(arena, path.Forward * 16);
        if (_contact.X == 0) arena.Water?.Strike(_contact.Y);
        DanmakuCombatSounds.PlayColonImpact(.65f);
        // Keep the contact alive through the last collision poll at the wall.
        await Animate(.045f, (t, dt) =>
        {
            _actor.Pose("slam", 16 + t, dt, path.End, turn, squash: .16f * t);
        });
        if (_shell != null) _shell.Consumed = true;
        _shell = null;
        if (rage)
            await Animate(.14f, (t, dt) => _actor.Pose("slam", 17 - t, dt, path.End, turn, squash: .16f * (1 - t)));
        return path;
    }

    private async Task Spray(Vector2 stand, SpinnerPath.Charge? impact)
    {
        const float rate = 15; // stretch the 30 fps spray event to one readable revolution pair
        SfxCmd.Play(Sound + "spin");
        void Sample(float frame, float dt)
        {
            float seconds = frame / rate;
            Vector2 center = impact?.Rebound(seconds) ?? stand;
            float rotation = impact != null ? MathF.PI * SpinnerPath.Smooth(frame / 6) : 0;
            _actor.Pose("spray", frame, dt, center, rotation,
                squash: impact != null ? .16f * MathF.Exp(-20 * seconds) : 0);
        }
        int next = 0;
        float started = _time;
        await Animate(23 / rate, (t, dt) =>
        {
            float frame = t * 23;
            // Sample the actual nozzle at each scheduled emission, including
            // frames skipped on slower clients. Render once at the current time.
            while (next < SpinnerPath.DropCount && SpinnerPath.EmissionFrame(next) <= frame)
            {
                float at = SpinnerPath.EmissionFrame(next);
                Sample(at, 0);
                var dir = (_actor.Mouth - _actor.Center).Normalized();
                var origin = _actor.Mouth + dir * 6;
                float speed = 288 + 22 * MathF.Sin(next * 2.41f);
                string type = impact == null ? DanmakuBulletResolveNetAction.SludgeOilTypeId : Ink;
                var bullet = Spawn(type, origin, next % 3 == 0 ? 12 : 9, "spinner.spray", next);
                if (bullet != null)
                    _drops.Add(new Drop(bullet, started + at / rate, origin, dir * speed));
                next++;
            }
            Sample(frame, dt);
        });
        var last = _actor.Center;
        float turn = _actor.Angle;
        await Animate(1.65f, (t, dt) =>
        {
            float mix = SpinnerPath.Smooth(t);
            var at = last + Vector2.Up * (13 * MathF.Sin(t * MathF.PI));
            _actor.Pose("spray", 23 + 28 * mix, dt, at, turn * (1 - mix));
        });
    }

    private DanmakuBullet? Spawn(string type, Vector2 center, float radius, string site, int ordinal)
    {
        var size = Vector2.One * (2 * radius);
        return _field.SpawnAt(new DanmakuBullet
        {
            TypeId = type, Position = center - size / 2, Velocity = Vector2.Zero,
            VisualSize = size, HitboxSize = size, TexturePath = string.Empty,
            Damage = damage, GrazePoints = type == Shell ? 3 : 1, Indestructible = type == Shell,
            CullMargin = 120, EllipticalHitbox = true,
        }, enemy, site, (uint)ordinal);
    }

    private async Task Animate(float duration, Action<float, float> pose)
    {
        float elapsed = 0;
        while (elapsed < duration)
        {
            float dt;
            do
            {
                dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                if (!enemy.Creature.IsAlive || !_field.IsSimulationLive(_generation)) throw new OperationCanceledException();
            } while (Paused);
            dt = MathF.Min(dt, duration - elapsed);
            elapsed += dt;
            _time += dt;
            pose(elapsed / duration, dt);
            TickResidue(dt);
            foreach (var drop in _drops)
            {
                var b = drop.Bullet;
                if (b.Consumed) continue;
                float age = _time - drop.Born;
                var p = SpinnerPath.DropPosition(drop.From, drop.Speed, age);
                float radius = b.HitboxSize.X / 2;
                if (SpreadAtWall(b.GetHitbox().GetCenter(), p, radius, dt))
                    b.Consumed = true;
                else if (age >= 2.1f)
                {
                    // Short, harmless fade for a shot expiring in open water.
                    _drips.Add(new Drip(_time, p, drop.Velocity(age), radius, false, .14f));
                    b.Consumed = true;
                }
                else b.Position = p - b.HitboxSize / 2;
            }
            _art.QueueRedraw();
            _oil.QueueRedraw();
        }
    }

    private sealed record Drop(DanmakuBullet Bullet, float Born, Vector2 From, Vector2 Speed)
    {
        internal Vector2 Velocity(float age) => Speed * MathF.Exp(-.54f * age) + Vector2.Up * (26 * age);
    }
}
