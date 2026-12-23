using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;

namespace BBT_STR.Combat.Patterns;

/// <summary>The single Seapunk in the Underdocks teaches the blade, then lets
/// the player choose a branch. The mixed encounter retains its original moves.</summary>
internal sealed class SeapunkPattern(bool spin, bool reinforced)
{
    internal const string Pearl = "seapunk_pearl";
    private readonly List<(int Index, DanmakuBullet Bullet)> _pearls = [];
    private readonly Node2D _water = new() { Name = "Undertow" };
    private readonly Node2D _prompt = new() { Name = "CyanLesson", ZIndex = 10 };
    private readonly CyanHint _hint = new();
    private readonly SeapunkWake _wake = new(spin);
    private float _ripple = -1;
    internal float Frame { get; private set; }
    internal bool Lesson => !spin && !reinforced;

    internal static DanmakuArenaOpenConfig Opening() => new()
    {
        SoulColor = DanmakuSoulColor.Cyan,
        SoulArrivals = CombatManager.Instance?.DebugOnlyGetState()?.Players.ToDictionary(
            p => p.NetId, _ => SeapunkScore.Arrival - Vector2.One * 168),
    };

    internal static void Register()
    {
        DanmakuPatternRegistry.Register(SeapunkScore.Kick, 0, (m,d) => new SeapunkPattern(false,false).Run(m,d));
        DanmakuPatternRegistry.Register(SeapunkScore.Kick, 1, (m,d) => new SeapunkPattern(false,true).Run(m,d));
        DanmakuPatternRegistry.Register(SeapunkScore.Spin, 0, (m,d) => new SeapunkPattern(true,false).Run(m,d));
        DanmakuPatternRegistry.Register(SeapunkScore.Spin, 1, (m,d) => new SeapunkPattern(true,true).Run(m,d));
    }

    private async Task Run(MonsterModel monster, int damage)
    {
        if (DanmakuArenaHost.Arena is not { } arena) return;
        var field = arena.BulletField;
        field.BeginSimulation(monster, arena.LocalSoul);
        var generation = field.SimulationGeneration;
        try
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!field.IsSimulationLive(generation)) return;
            var bounds = field.PlayableBounds.Size;
            field.Seapunk = this;
            field.Node.AddChild(_water);
            field.Node.AddChild(_prompt);
            _water.Draw += () => DrawWater(bounds);
            _prompt.Draw += () => _hint.Draw(_prompt, bounds);

            if (monster is Seapunk)
            {
                SfxCmd.Play("event:/sfx/enemy/enemy_attacks/seapunk/seapunk_" + (spin ? "kick_multi" : "kick"));
                _ = TaskHelper.RunSafely(CreatureCmd.TriggerAnim(monster.Creature, spin ? "MultiAttack" : "Attack", 0.15f));
            }
            var groups = Enumerable.Range(0, spin ? 4 : 1).Select(_ => new HashSet<ulong>()).ToArray();
            var count = SeapunkScore.Count(spin, reinforced);
            for (var i = 0; i < count; i++)
            {
                var point = SeapunkScore.Position(spin, reinforced, i, 0);
                var shot = CreatePearl(point, Math.Max(1, damage), groups[i % groups.Length]);
                if (field.SpawnAt(shot, monster, "seapunk.pearls", (uint)i) is { } live)
                    _pearls.Add((i, live));
            }
            DanmakuTimeStopController.OnPearlsReady(arena);
            DanmakuTimeStopSounds.Pearl(0.83f);
            var duration = reinforced ? (spin ? 210 : 187) : spin ? 231 : 154;
            var clear = 0f;
            var cued = false;
            var launched = false;
            while (Frame < duration && field.IsSimulationLive(generation) && monster.Creature.IsAlive)
            {
                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!field.IsSimulationLive(generation)) break;
                Sample(Frame + dt * 30);
                if (monster is Seapunk) _wake.Follow(monster, field, Frame);
                var ready = Lesson && SeapunkScore.CanTeach(Frame) && DanmakuCyanSoulGameplay.Charges > 0;
                if (ready && !cued)
                {
                    DanmakuTimeStopSounds.Pearl(1.30f);
                    _ripple = Frame;
                    cued = true;
                }
                if (!launched && Frame >= (spin ? 73 : 94))
                {
                    DanmakuTimeStopSounds.Pearl(0.70f);
                    launched = true;
                }
                _hint.Set(ready ? "stop" : null);
                _prompt.QueueRedraw();
                if (!_pearls.Any(p => !p.Bullet.Consumed))
                {
                    clear += dt;
                    if (clear >= 0.65f) break;
                }
            }
        }
        finally
        {
            if (ReferenceEquals(field.Seapunk, this)) field.Seapunk = null;
            if (GodotObject.IsInstanceValid(_water)) _water.QueueFree();
            if (GodotObject.IsInstanceValid(_prompt)) _prompt.QueueFree();
            if (generation == field.SimulationGeneration)
            {
                field.RemoveByTypeId(Pearl);
                field.EndSimulation();
            }
        }
    }

    internal void Freeze(float frame)
    {
        _prompt.Hide();
        if (frame is >= 0 and <= 231) Sample(frame);
    }

    private void Sample(float frame)
    {
        Frame = frame;
        foreach (var (index, shot) in _pearls)
        {
            if (shot.Consumed) continue;
            var p = SeapunkScore.Position(spin, reinforced, index, frame);
            var next = SeapunkScore.Position(spin, reinforced, index, frame + 1);
            shot.Position = p - shot.HitboxSize / 2;
            shot.Velocity = (next - p) * 30;
        }
        _water.QueueRedraw();
    }

    private static DanmakuBullet CreatePearl(Vector2 center, int damage, HashSet<ulong>? hits) => new()
    {
        TypeId = Pearl, Position = center - Vector2.One * 7, Velocity = Vector2.Zero,
        VisualSize = Vector2.One * 18, HitboxSize = Vector2.One * 14, EllipticalHitbox = true,
        TexturePath = "", GrazePoints = 2, Damage = damage, SharedHitPlayers = hits,
    };

    internal static void Practice(DanmakuArena arena, DanmakuSoul soul)
    {
        var field = arena.BulletField;
        field.RemoveByTypeId(Pearl);
        soul.Node.Position += SeapunkScore.Arrival - soul.GetHitbox().GetCenter();
        for (var i = 0; i < SeapunkScore.Count(true, false); i++)
            field.AddPracticeTarget(CreatePearl(SeapunkScore.Position(true, false, i, 46), 1, null), (uint)i);
    }

    internal static Control CreateVisual(DanmakuBullet shot)
    {
        var node = new Control
        {
            Name = "SeaPearl", MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = shot.HitboxSize, Position = shot.Position,
        };
        node.Draw += () =>
        {
            var p = shot.HitboxSize / 2;
            var tail = -shot.Velocity.LimitLength(380) * 0.095f;
            if (tail.LengthSquared() > 2)
            {
                var n = tail.Normalized().Orthogonal() * 6;
                node.DrawColoredPolygon([p - n, p + n, p + tail], new Color("43b9d473"));
                node.DrawLine(p + n * 0.88f, p + tail, new Color("b3e5ff86"), 1.5f, true);
            }
            node.DrawCircle(p, 11, new Color("178cc143"));
            node.DrawCircle(p, 8.5f, new Color("e6faff"));
            node.DrawCircle(p, 6.6f, new Color("5ba3ce"));
            node.DrawCircle(p + new Vector2(-1, -1), 5.5f, new Color("c5f3ff"));
            node.DrawCircle(p - new Vector2(2.5f, 3), 3.2f, Colors.White);
            node.DrawArc(p, 6.6f, 0.35f, 1.6f, 8, new Color("e7ffff"), 1.6f, true);
        };
        return node;
    }

    private void DrawWater(Vector2 size)
    {
        var age = Frame / 30;
        // Colour only this wave's glass. Its drawing leaves with the attack, including
        // when a counterattack or transition takes the field away mid-animation.
        var dial = Mathf.SmoothStep(0, 12, Frame);
        var edge = new Color("157f91").Lerp(new Color("55efe2"), 0.52f + Mathf.Sin(age * 3) * 0.21f);
        var box = new Rect2(Vector2.Zero,size);
        _water.DrawRect(box.Grow(6), new Color(edge,dial), false, 12);
        _water.DrawRect(box.Grow(9), new Color("85fff5") with { A = dial }, false, 2);
        _water.DrawRect(box.Grow(1), new Color("063846") with { A = dial }, false, 2);
        for (var side = 0; side < 2; side++)
        {
            var x = side == 0 ? -6 : size.X + 6;
            for (var j = 0; j < 6; j++)
            {
                var u = (age * 0.44f + j / 6f) % 1;
                var y = size.Y * (side == 0 ? 1 - u : u);
                var a = Mathf.Sin(u * Mathf.Pi) * dial;
                _water.DrawLine(new(x, y-9), new(x,y+9), new Color(0.82f,1,1,a), 2);
            }
        }
        if (_ripple >= 0 && Frame < _ripple + 14)
        {
            var u = (Frame - _ripple) / 14;
            foreach (var (_, b) in _pearls)
                if (!b.Consumed)
                    _water.DrawArc(b.GetHitbox().GetCenter(), 10 + 12 * u, 0, Mathf.Tau, 24,
                        new Color(0.52f, 1, 0.96f, Mathf.Max(0,1-u)), 2, true);
        }
        // Narrow bands of foam along the glass, separate from the brighter projectiles.
        for (var band = 0; band < 3; band++)
        {
            var points = new Vector2[49];
            for (var i = 0; i < points.Length; i++)
            {
                var y = 5 + band * 4 + 3 * Mathf.Sin(i * 0.31f + age * 2.2f + band)
                    + 2 * Mathf.Sin(i * 0.64f - age * 3.4f);
                points[i] = new Vector2(i * size.X / 48, size.Y - y).Round();
            }
            _water.DrawPolyline(points, new Color(0.14f, 0.58f, 0.77f, 0.50f - band * 0.13f), 2, true);
        }
        for (var i = 0; i < 22; i++)
        {
            var u = (i * 0.47f + age * 0.13f) % 1;
            var x = 6 + (i * 41 + 3 * Mathf.Cos(u * 15)) % (size.X - 12);
            var p = new Vector2(x, size.Y - u * size.Y);
            _water.DrawLine(p, p + Vector2.Up * (2 + i % 4), new Color(0.3f,0.78f,1,0.2f*(1-u)), 1.5f);
        }
        _wake.Draw(_water,Frame);
    }
}
