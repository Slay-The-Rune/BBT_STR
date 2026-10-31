using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=38</c> 致命射击。预警线连着灵魂和刺客 CenterPos，出现之后还跟着灵魂走。
/// 到点线停住，刺客立刻沿这条直线突进，留下全身姿态残影，不是刀光。去回各一次。
/// d=0：约 0.6 秒出线，线出现后再动约 0.4 秒。d≥1：约 0.4 秒出线，再动约 0.6 秒。
/// 线一停就沿锁定的直线突进，不再追魂。刺穿后只站定片刻，回刺用同款预警，不把停顿拉成空档。刺回框右侧后回原位。
/// </summary>
internal static class DanmakuRubyRaiderKillshotPattern
{
    internal const int PatternId = 38;

    /// <summary>刺穿到另一侧后站定片刻。残影还在，不是空等。</summary>
    private const float PierceHoldSeconds = 0.42f;

    /// <summary>突进速度。框宽大约三百多像素，这一档大约一闪就到对面。</summary>
    private const float DashSpeed = 2800f;

    /// <summary>沿路径隔这么远留一具身体，能数出姿态，不会糊成一条光。</summary>
    private const float BodyGhostSpacing = 72f;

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

                if (!await WaitAndFade(enemy, field, actor, PierceHoldSeconds))
                    return;

                await DashOnce(arena, field, bounds, enemy, actor, damagePerBullet, firstTrack, forceRight: true);
                await actor.SlideHome(0.32f, enemy, field);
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
                actor.TickGhosts(dt);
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
        if (field.Spawn(bullet, enemy) == null)
            return false;

        var distance = from.DistanceTo(end);
        var duration = Mathf.Clamp(distance / DashSpeed, 0.1f, 0.16f);
        var traveled = 0f;
        var sinceGhost = 0f;
        var previous = from;
        actor.SpawnGhost(arena.Interior, from, direction);
        while (traveled < duration)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!DanmakuRubyRaiderSession.Alive(enemy, field))
                return false;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            traveled += dt;
            var t = Mathf.Clamp(traveled / duration, 0f, 1f);
            var point = from.Lerp(end, t);
            actor.Place(point);
            DanmakuRubyRaiderBullets.SetPose(bullet, point, direction.Angle());
            sinceGhost += previous.DistanceTo(point);
            previous = point;
            if (sinceGhost >= BodyGhostSpacing)
            {
                sinceGhost -= BodyGhostSpacing;
                actor.SpawnGhost(arena.Interior, point, direction);
            }

            actor.TickGhosts(dt);
        }

        bullet.Consumed = true;
        actor.Place(end);
        actor.SpawnGhost(arena.Interior, end, direction);
        return true;
    }

    /// <summary>停着的时候残影还要按自己的时间淡掉，不能冻在半透明上。</summary>
    private static async Task<bool> WaitAndFade(
        MonsterModel enemy,
        DanmakuBulletField field,
        AssassinActor actor,
        float seconds)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!DanmakuRubyRaiderSession.Alive(enemy, field))
                return false;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            elapsed += dt;
            actor.TickGhosts(dt);
        }

        return DanmakuRubyRaiderSession.Alive(enemy, field);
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
                Width = 3.5f,
                DefaultColor = new Color(1f, 0.12f, 0.12f, 0.95f),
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
            var body = TryDuplicateBody();
            if (body != null)
            {
                _ghosts.Add(new Ghost(body));
                return;
            }

            SpawnBodySilhouette(parent, fieldPoint, direction);
        }

        /// <summary>
        /// 复制刺客当前的身体节点，冻在这一帧的姿态上。
        /// 残影是全身轮廓，不是单独的刀。复制失败时改画一具完整的突进身形。
        /// </summary>
        private Node2D? TryDuplicateBody()
        {
            if (_visuals == null || !GodotObject.IsInstanceValid(_visuals))
                return null;

            var parent = _visuals.GetParent();
            if (parent == null || !GodotObject.IsInstanceValid(parent))
                return null;

            var pose = ReadSpinePose(_visuals);
            var transform = _visuals.GlobalTransform;
            Node copyNode;
            try
            {
                copyNode = _visuals.Duplicate((int)Node.DuplicateFlags.UseInstantiation);
            }
            catch (Exception)
            {
                return null;
            }

            if (copyNode is not Node2D copy)
            {
                if (GodotObject.IsInstanceValid(copyNode))
                    copyNode.QueueFree();
                return null;
            }

            try
            {
                copy.Name = "RubyAssassinAfterimage";
                copy.ZIndex = _visuals.ZIndex - 1;
                copy.Modulate = new Color(1f, 0.94f, 0.96f, 0.86f);
                ClearUniqueNames(copy, 0);
                parent.AddChildSafely(copy);
                copy.GlobalTransform = transform;
                QuietDrivers(copy, 0);
                var spine = FindSpineSprite(copy, 0);
                if (spine != null)
                {
                    ReseatSpineSkeleton(spine);
                    FreezePose(spine, pose);
                }

                copy.ProcessMode = Node.ProcessModeEnum.Disabled;
                return copy;
            }
            catch (Exception)
            {
                if (GodotObject.IsInstanceValid(copy))
                    copy.QueueFree();
                return null;
            }
        }

        /// <summary>
        /// 复制不到真身时，画一具朝突进方向扑出的全身：头、斗篷、躯干、双臂、双腿都在。
        /// 比 40px 的心大出两倍以上，站在框里是个人刚划过去，不是刀光或碎片。
        /// </summary>
        private void SpawnBodySilhouette(Control parent, Vector2 fieldPoint, Vector2 direction)
        {
            if (!GodotObject.IsInstanceValid(parent))
                return;

            var root = new Node2D
            {
                Name = "RubyAssassinBodyGhost",
                Position = fieldPoint,
                Rotation = direction.Angle(),
                Scale = new Vector2(1.15f, 1.15f),
                ZIndex = 2,
                Modulate = new Color(1f, 0.96f, 0.97f, 0.92f),
            };

            var cloak = new Color(0.16f, 0.02f, 0.05f);
            var body = new Color(0.46f, 0.08f, 0.12f);
            var limb = new Color(0.30f, 0.05f, 0.08f);
            var hood = new Color(0.58f, 0.12f, 0.16f);
            var face = new Color(0.72f, 0.58f, 0.52f);
            Poly(root, cloak, [new Vector2(-78f, -4f), new Vector2(-22f, -36f), new Vector2(8f, -18f), new Vector2(4f, 34f), new Vector2(-64f, 28f)]);
            Poly(root, body, [new Vector2(-8f, -22f), new Vector2(36f, -26f), new Vector2(42f, 16f), new Vector2(-4f, 20f)]);
            Poly(root, limb, [new Vector2(-36f, 8f), new Vector2(-8f, 10f), new Vector2(-14f, 28f), new Vector2(-48f, 22f)]);
            Poly(root, limb, [new Vector2(6f, 10f), new Vector2(28f, 8f), new Vector2(62f, 30f), new Vector2(46f, 38f), new Vector2(4f, 24f)]);
            Poly(root, limb, [new Vector2(-16f, -8f), new Vector2(6f, -16f), new Vector2(14f, 2f), new Vector2(-10f, 8f)]);
            Poly(root, limb, [new Vector2(8f, -12f), new Vector2(30f, -20f), new Vector2(86f, -2f), new Vector2(78f, 10f), new Vector2(22f, 4f)]);
            Poly(root, hood, [new Vector2(22f, -18f), new Vector2(40f, -58f), new Vector2(72f, -40f), new Vector2(64f, -10f), new Vector2(34f, -6f)]);
            Poly(root, face, [new Vector2(36f, -40f), new Vector2(54f, -48f), new Vector2(62f, -30f), new Vector2(48f, -20f), new Vector2(34f, -24f)]);
            Poly(root, body, [new Vector2(40f, -34f), new Vector2(56f, -42f), new Vector2(52f, -22f), new Vector2(36f, -18f)]);
            parent.AddChildSafely(root);
            _ghosts.Add(new Ghost(root));
        }

        private static void Poly(Node2D root, Color color, Vector2[] points) =>
            root.AddChild(new Polygon2D
            {
                Color = color,
                Polygon = points,
            });

        private readonly struct SpinePose
        {
            internal string Name { get; init; }

            internal float Time { get; init; }
        }

        private static SpinePose ReadSpinePose(Node visuals)
        {
            try
            {
                var spine = FindSpineSprite(visuals, 0);
                if (spine == null || !spine.HasMethod("get_animation_state"))
                    return default;

                var state = spine.Call("get_animation_state").AsGodotObject();
                if (state == null || !state.HasMethod("get_current"))
                    return default;

                var entryVar = state.Call("get_current", 0);
                if (entryVar.VariantType != Variant.Type.Object)
                    return default;

                var entry = entryVar.AsGodotObject();
                if (entry == null || !entry.HasMethod("get_animation"))
                    return default;

                var animVar = entry.Call("get_animation");
                if (animVar.VariantType != Variant.Type.Object)
                    return default;

                var anim = animVar.AsGodotObject();
                var name = anim != null && anim.HasMethod("get_name") ? anim.Call("get_name").AsString() : "";
                var time = 0f;
                if (entry.HasMethod("get_track_time"))
                    time = entry.Call("get_track_time").AsSingle();
                else if (entry.HasMethod("get_animation_time"))
                    time = entry.Call("get_animation_time").AsSingle();

                return new SpinePose { Name = name ?? "", Time = time };
            }
            catch (Exception)
            {
                return default;
            }
        }

        private static void FreezePose(Node spine, SpinePose pose)
        {
            try
            {
                if (!string.IsNullOrEmpty(pose.Name) && spine.HasMethod("get_animation_state"))
                {
                    var state = spine.Call("get_animation_state").AsGodotObject();
                    if (state != null)
                    {
                        var entryVar = state.Callv("set_animation", [pose.Name, false, 0]);
                        if (entryVar.VariantType == Variant.Type.Object && entryVar.AsGodotObject() is { } entry)
                        {
                            if (entry.HasMethod("set_track_time"))
                                entry.Call("set_track_time", pose.Time);
                            else
                                entry.Set("track_time", pose.Time);

                            if (entry.HasMethod("set_time_scale"))
                                entry.Call("set_time_scale", 0f);
                        }
                    }
                }

                if (spine.HasMethod("update_skeleton"))
                    spine.Call("update_skeleton", 0f);
            }
            catch (Exception)
            {
                // 姿态对不上时仍留着复制出来的全身，不能退回刀光。
            }
        }

        private static void ReseatSpineSkeleton(Node sprite)
        {
            Variant res = default;
            if (sprite.HasMethod("get_skeleton_data_res"))
                res = sprite.Call("get_skeleton_data_res");
            else
                res = sprite.Get("skeleton_data_res");

            if (res.VariantType != Variant.Type.Object || res.AsGodotObject() == null)
                return;

            if (sprite.HasMethod("set_skeleton_data_res"))
                sprite.Call("set_skeleton_data_res", res);
            else
                sprite.Set("skeleton_data_res", res);
        }

        private static Node? FindSpineSprite(Node node, int depth)
        {
            if (depth > 6 || !GodotObject.IsInstanceValid(node))
                return null;

            if (node.GetClass() == "SpineSprite" || node.IsClass("SpineSprite"))
                return node;

            foreach (var child in node.GetChildren())
            {
                if (!GodotObject.IsInstanceValid(child))
                    continue;

                var found = FindSpineSprite(child, depth + 1);
                if (found != null)
                    return found;
            }

            return null;
        }

        private static void ClearUniqueNames(Node node, int depth)
        {
            if (depth > 8 || !GodotObject.IsInstanceValid(node))
                return;

            node.UniqueNameInOwner = false;
            foreach (var child in node.GetChildren())
            {
                if (GodotObject.IsInstanceValid(child))
                    ClearUniqueNames(child, depth + 1);
            }
        }

        private static void QuietDrivers(Node node, int depth)
        {
            if (depth > 8 || !GodotObject.IsInstanceValid(node))
                return;

            var cls = node.GetClass();
            if (cls == "AnimationTree" || node.IsClass("AnimationTree"))
            {
                node.Set("active", false);
                node.ProcessMode = Node.ProcessModeEnum.Disabled;
            }
            else if (cls == "AnimationPlayer" || node.IsClass("AnimationPlayer"))
            {
                if (node.HasMethod("stop"))
                    node.Call("stop");

                node.ProcessMode = Node.ProcessModeEnum.Disabled;
            }

            foreach (var child in node.GetChildren())
            {
                if (GodotObject.IsInstanceValid(child))
                    QuietDrivers(child, depth + 1);
            }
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
            private readonly float _startAlpha;
            private float _elapsed;

            internal Ghost(Node2D node)
            {
                _node = node;
                _startAlpha = node.Modulate.A;
            }

            internal bool Tick(float delta)
            {
                _elapsed += delta;
                if (!GodotObject.IsInstanceValid(_node))
                    return true;

                const float hold = 0.2f;
                const float fade = 0.52f;
                if (_elapsed < hold)
                    return false;

                var t = Mathf.Clamp((_elapsed - hold) / fade, 0f, 1f);
                var held = _node.Modulate;
                _node.Modulate = held with { A = _startAlpha * (1f - t) };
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
