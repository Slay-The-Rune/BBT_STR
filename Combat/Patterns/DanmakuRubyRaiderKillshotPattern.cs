using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=38</c> 致命射击。预警线连接灵魂和刺客 CenterPos，锁定后沿直线突进并留残影。
/// d=0：0.6 秒后出线，再动 0.4 秒。d≥1：0.4 秒后出线，再动 0.6 秒。刺回右侧后回原位。
/// 默认红魂，不改魂色。
/// </summary>
internal static class DanmakuRubyRaiderKillshotPattern
{
    internal const int PatternId = 38;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, openDelay: 0.6f, firstTrack: 0.4f);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, openDelay: 0.4f, firstTrack: 0.6f);

    private static Task RunAsync(MonsterModel enemy, int damagePerBullet, float openDelay, float firstTrack) =>
        DanmakuRubyRaiderSession.Run(enemy, async (arena, field, bounds) =>
        {
            var actor = AssassinActor.TryBind(enemy);
            try
            {
                if (!await DanmakuRubyRaiderSession.Wait(enemy, field, openDelay))
                    return;

                if (!await DashOnce(arena, field, bounds, enemy, actor, damagePerBullet, firstTrack, forceRight: false))
                    return;

                if (!await DanmakuRubyRaiderSession.Wait(enemy, field, 0.48f))
                    return;

                await DashOnce(arena, field, bounds, enemy, actor, damagePerBullet, trackSeconds: 0.4f, forceRight: true);
                await actor.SlideHome(0.4f, enemy, field);
            }
            finally
            {
                actor.ClearGhosts();
                actor.SnapHome();
            }
        });

    private static async Task<bool> DashOnce(
        DanmakuArena arena,
        DanmakuBulletField field,
        Rect2 bounds,
        MonsterModel enemy,
        AssassinActor actor,
        int damage,
        float trackSeconds,
        bool forceRight)
    {
        var line = WarningLine.TryCreate(arena.Interior);
        DanmakuCombatSounds.PlayAlert();
        var from = actor.CenterField(bounds);
        var to = DanmakuRubyRaiderSession.TrySoulCenter(arena) ?? bounds.GetCenter();
        var elapsed = 0f;
        try
        {
            while (elapsed < trackSeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!DanmakuRubyRaiderSession.Alive(enemy, field))
                    return false;

                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                elapsed += dt;
                from = actor.CenterField(bounds);
                to = DanmakuRubyRaiderSession.TrySoulCenter(arena) ?? to;
                line?.Set(from, to);
            }
        }
        finally
        {
            line?.Dispose();
        }

        if (!DanmakuRubyRaiderSession.Alive(enemy, field))
            return false;

        var direction = to - from;
        if (direction.LengthSquared() < 4f)
            direction = Vector2.Left;
        direction = direction.Normalized();
        var end = forceRight
            ? EndOnRight(bounds, from, direction)
            : EndPastBox(bounds, from, direction);

        TaskHelper.RunSafely(CreatureCmd.TriggerAnim(enemy.Creature, "Attack", 0.08f));
        DanmakuCombatSounds.PlayKnightCut();
        var bullet = DanmakuRubyRaiderBullets.CreateDash(from, direction.Angle(), damage);
        field.Spawn(bullet, enemy);

        var distance = from.DistanceTo(end);
        var duration = Mathf.Clamp(distance / 1500f, 0.16f, 0.38f);
        var traveled = 0f;
        var ghost = 0f;
        while (traveled < duration)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!DanmakuRubyRaiderSession.Alive(enemy, field))
                return false;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            traveled += dt;
            var t = Mathf.Clamp(traveled / duration, 0f, 1f);
            var eased = t * t;
            var point = from.Lerp(end, eased);
            actor.Place(point);
            DanmakuRubyRaiderBullets.SetPose(bullet, point, direction.Angle());
            ghost += dt;
            if (ghost >= 0.028f)
            {
                ghost = 0f;
                actor.SpawnGhost(arena.Interior, point, direction);
            }

            actor.TickGhosts(dt);
        }

        bullet.Consumed = true;
        actor.Place(end);
        return true;
    }

    private static Vector2 EndPastBox(Rect2 bounds, Vector2 from, Vector2 direction)
    {
        var point = from;
        var seenInside = bounds.HasPoint(from);
        var step = direction * 14f;
        for (var i = 0; i < 120; i++)
        {
            point += step;
            if (bounds.HasPoint(point))
                seenInside = true;
            else if (seenInside)
                return point + direction * 40f;
        }

        return from + direction * (bounds.Size.Length() + 80f);
    }

    private static Vector2 EndOnRight(Rect2 bounds, Vector2 from, Vector2 direction)
    {
        var rightX = bounds.Position.X + bounds.Size.X + 56f;
        if (Mathf.Abs(direction.X) > 0.08f)
        {
            var t = (rightX - from.X) / direction.X;
            if (t > 8f)
            {
                var y = Mathf.Clamp(from.Y + direction.Y * t, bounds.Position.Y + 16f, bounds.Position.Y + bounds.Size.Y - 16f);
                return new Vector2(rightX, y);
            }
        }

        return new Vector2(
            rightX,
            Mathf.Clamp(from.Y, bounds.Position.Y + 16f, bounds.Position.Y + bounds.Size.Y - 16f));
    }

    private sealed class WarningLine : IDisposable
    {
        private readonly Line2D _line;

        private WarningLine(Line2D line) => _line = line;

        internal static WarningLine? TryCreate(Control parent)
        {
            if (!GodotObject.IsInstanceValid(parent))
                return null;

            var line = new Line2D
            {
                Name = "RubyKillshotWarning",
                ZIndex = 3,
                Width = 2f,
                DefaultColor = Colors.Red,
                Antialiased = true,
            };
            parent.AddChildSafely(line);
            return new WarningLine(line);
        }

        internal void Set(Vector2 start, Vector2 end) => _line.Points = [start, end];

        public void Dispose()
        {
            if (GodotObject.IsInstanceValid(_line))
                _line.QueueFree();
        }
    }

    private sealed class AssassinActor
    {
        private readonly NCreature? _creature;
        private readonly Node2D? _visuals;
        private readonly Node2D? _marker;
        private readonly Vector2 _home;
        private readonly Vector2 _centerOffsetGlobal;
        private readonly List<Ghost> _ghosts = [];

        private AssassinActor(NCreature? creature, Node2D? visuals, Node2D? marker, Vector2 home, Vector2 centerOffsetGlobal)
        {
            _creature = creature;
            _visuals = visuals;
            _marker = marker;
            _home = home;
            _centerOffsetGlobal = centerOffsetGlobal;
        }

        internal static AssassinActor TryBind(MonsterModel enemy)
        {
            var creature = NCombatRoom.Instance?.GetCreatureNode(enemy.Creature);
            var visuals = creature?.Visuals as Node2D;
            Node2D? marker = null;
            if (creature != null && GodotObject.IsInstanceValid(creature))
            {
                marker = creature.GetNodeOrNull<Node2D>("%CenterPos")
                    ?? creature.FindChild("CenterPos", recursive: true, owned: false) as Node2D;
            }

            var home = visuals != null && GodotObject.IsInstanceValid(visuals) ? visuals.Position : Vector2.Zero;
            var offset = Vector2.Zero;
            if (visuals != null && GodotObject.IsInstanceValid(visuals))
            {
                var centerGlobal = marker != null && GodotObject.IsInstanceValid(marker)
                    ? marker.GlobalPosition
                    : visuals.GlobalPosition;
                offset = centerGlobal - visuals.GlobalPosition;
            }

            return new AssassinActor(creature, visuals, marker, home, offset);
        }

        internal Vector2 CenterField(Rect2 bounds)
        {
            if (_visuals != null && GodotObject.IsInstanceValid(_visuals))
            {
                var global = _visuals.GlobalPosition + _centerOffsetGlobal;
                var field = DanmakuCoordBridge.TryGlobalToBulletField(global);
                if (field is { } point)
                    return point;
            }

            if (_marker != null && GodotObject.IsInstanceValid(_marker))
            {
                var field = DanmakuCoordBridge.TryGlobalToBulletField(_marker.GlobalPosition);
                if (field is { } point)
                    return point;
            }

            return bounds.GetCenter();
        }

        internal void Place(Vector2 fieldPoint)
        {
            if (_creature == null || _visuals == null
                || !GodotObject.IsInstanceValid(_creature)
                || !GodotObject.IsInstanceValid(_visuals))
                return;

            var centerGlobal = DanmakuCoordBridge.TryBulletFieldToGlobal(fieldPoint);
            if (centerGlobal is not { } global)
                return;

            var visualGlobal = global - _centerOffsetGlobal;
            _visuals.Position = _creature.GetGlobalTransformWithCanvas().AffineInverse() * visualGlobal;
        }

        internal async Task SlideHome(float seconds, MonsterModel enemy, DanmakuBulletField field)
        {
            if (_visuals == null || !GodotObject.IsInstanceValid(_visuals))
                return;

            var from = _visuals.Position;
            var elapsed = 0f;
            while (elapsed < seconds)
            {
                if (!DanmakuRubyRaiderSession.Alive(enemy, field) || !GodotObject.IsInstanceValid(_visuals))
                    return;

                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                elapsed += dt;
                TickGhosts(dt);
                var t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp(elapsed / seconds, 0f, 1f));
                _visuals.Position = from.Lerp(_home, t);
            }

            if (GodotObject.IsInstanceValid(_visuals))
                _visuals.Position = _home;
        }

        internal void SnapHome()
        {
            if (_visuals != null && GodotObject.IsInstanceValid(_visuals))
                _visuals.Position = _home;
        }

        internal void SpawnGhost(Control parent, Vector2 fieldPoint, Vector2 direction)
        {
            if (!GodotObject.IsInstanceValid(parent))
                return;

            var root = new Node2D
            {
                Name = "RubyDashGhost",
                Position = fieldPoint,
                Rotation = direction.Angle(),
                ZIndex = 1,
            };
            var slash = new Polygon2D
            {
                Color = new Color(1f, 0.86f, 0.9f, 0.72f),
                Polygon = [new Vector2(-30f, -3.5f), new Vector2(34f, 0f), new Vector2(-30f, 3.5f)],
            };
            root.AddChild(slash);
            parent.AddChildSafely(root);
            _ghosts.Add(new Ghost(root));
        }

        internal void TickGhosts(float delta)
        {
            for (var i = _ghosts.Count - 1; i >= 0; i--)
            {
                if (_ghosts[i].Tick(delta))
                    _ghosts.RemoveAt(i);
            }
        }

        internal void ClearGhosts()
        {
            foreach (var ghost in _ghosts)
                ghost.Free();

            _ghosts.Clear();
        }

        private sealed class Ghost
        {
            private readonly Node2D _node;
            private float _elapsed;

            internal Ghost(Node2D node) => _node = node;

            internal bool Tick(float delta)
            {
                _elapsed += delta;
                if (!GodotObject.IsInstanceValid(_node))
                    return true;

                var t = Mathf.Clamp(_elapsed / 0.2f, 0f, 1f);
                _node.Modulate = Colors.White with { A = 1f - t };
                if (t < 1f)
                    return false;

                _node.QueueFree();
                return true;
            }

            internal void Free()
            {
                if (GodotObject.IsInstanceValid(_node))
                    _node.QueueFree();
            }
        }
    }
}
