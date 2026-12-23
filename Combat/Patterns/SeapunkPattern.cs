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
            _water.Draw += DrawWater;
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
            var duration = reinforced ? (spin ? 210 : 187) : spin ? 231 : 154;
            var clear = 0f;
            var cued = false;
            bool Finishing() => DanmakuCyanSoulGameplay.Cuts?.Finishing == true;
            while ((Frame < duration || Finishing()) && field.IsSimulationLive(generation) && monster.Creature.IsAlive)
            {
                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!field.IsSimulationLive(generation)) break;
                Sample(Frame + dt * 30);
                if (monster is Seapunk) _wake.Follow(monster, field, Frame);
                var ready = Lesson && SeapunkScore.CanTeach(Frame) && DanmakuCyanSoulGameplay.Charges > 0;
                if (ready && !cued)
                {
                    _ripple = Frame;
                    cued = true;
                }
                _hint.Set(ready ? "stop" : null);
                _prompt.QueueRedraw();
                if (!_pearls.Any(p => !p.Bullet.Consumed))
                {
                    clear += dt;
                    if (clear >= 0.65f && !Finishing()) break;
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

    internal Vector2 PositionAt(int index, float frame) => SeapunkScore.Position(spin, reinforced, index, frame);

    private void Sample(float frame)
    {
        Frame = frame;
        foreach (var (index, shot) in _pearls)
        {
            if (shot.Consumed || shot.CyanReserved) continue;
            // Reserved pearls sample this same curve in CyanCuts, before their
            // collision is resolved. Never overwrite a launched starter here.
            var p = PositionAt(index, frame);
            var next = PositionAt(index, frame + 1);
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

    private void DrawWater()
    {
        if (_ripple >= 0 && Frame < _ripple + 14)
        {
            var u = (Frame - _ripple) / 14;
            foreach (var (_, b) in _pearls)
                if (!b.Consumed && !b.CyanReserved)
                    _water.DrawArc(b.GetHitbox().GetCenter(), 10 + 12 * u, 0, Mathf.Tau, 24,
                        new Color(0.52f, 1, 0.96f, Mathf.Max(0,1-u)), 2, true);
        }
        _wake.Draw(_water,Frame);
    }
}
