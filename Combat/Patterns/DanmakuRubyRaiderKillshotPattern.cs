using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=38</c> 致命射击。预警线是穿过战斗框的贯穿直线，约 1 秒跟着灵魂，然后固定。
/// 固定后再空一拍，刺客才沿这条已经不动的线突进，去回各一次。跟踪时不攻击。
/// 突进残影照骑士身体残影：复制当前姿态，半透明，马上淡，并沿突进方向滑。
/// </summary>
internal static class DanmakuRubyRaiderKillshotPattern
{
    internal const int PatternId = 38;

    /// <summary>预警线跟着灵魂走的时间。口述约 1 秒，两档一样。</summary>
    private const float TrackSeconds = DanmakuRubyRaiderPace.KillshotTrackSeconds;

    /// <summary>线固定之后、出招之前。灵魂约 300px/s，这段够横着离开贯穿线。</summary>
    private const float LockedHoldSeconds = DanmakuRubyRaiderPace.KillshotLockedHoldSeconds;

    /// <summary>刺穿后在对面站定，去程残影在这一拍里淡完。</summary>
    private const float PierceHoldSeconds = DanmakuRubyRaiderPace.KillshotPierceSeconds;

    /// <summary>回到原位。盖住返程残影的淡出，不再一拽就位。</summary>
    private const float SlideHomeSeconds = DanmakuRubyRaiderPace.KillshotSlideSeconds;

    /// <summary>
    /// 突进速度。代表路程 450px 时大约 <see cref="DanmakuRubyRaiderPace.KillshotDashModelSeconds"/> 秒。
    /// 上下限避免短距离收成一帧，也避免从很远的出生点拖太久。
    /// </summary>
    private const float DashSpeed = 714f;

    private const float DashMinSeconds = 0.55f;

    private const float DashMaxSeconds = 0.72f;

    /// <summary>
    /// 骑士待机是每 4 帧盖一次（身体几乎不动，残影只差几像素）。
    /// 突进快得多，改成每 2 帧，沿路仍叠成一道身体，而不是散开的人影。
    /// </summary>
    private const float GhostSpacingSeconds = 2f / 30f;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, openDelay: DanmakuRubyRaiderPace.KillshotOpenSeconds);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, openDelay: DanmakuRubyRaiderPace.KillshotOpenSeconds);

    private static Task RunAsync(MonsterModel enemy, int damagePerBullet, float openDelay) =>
        DanmakuRubyRaiderSession.Run(enemy, async (arena, field, bounds) =>
        {
            var actor = AssassinActor.TryBind(enemy);
            try
            {
                if (!await DanmakuRubyRaiderSession.Wait(enemy, field, openDelay))
                    return;

                if (!await DashOnce(arena, field, bounds, enemy, actor, damagePerBullet))
                    return;

                if (!await WaitAndFade(enemy, field, actor, PierceHoldSeconds))
                    return;

                await DashOnce(arena, field, bounds, enemy, actor, damagePerBullet);
                await actor.SlideHome(SlideHomeSeconds, enemy, field);
            }
            finally
            {
                DanmakuCombatSounds.StopKnightRotatingLine();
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
        int damage)
    {
        var line = WarningLine.TryCreate(arena.Interior);
        // 出现：井字格直线预警同一声 alert.wav。跟踪：旋转斩瞄准的 knight_rotating_line 循环。
        DanmakuCombatSounds.PlayAlert();
        DanmakuCombatSounds.PlayKnightRotatingLine();
        var from = actor.CenterField(bounds);
        var soul = DanmakuRubyRaiderSession.TrySoulCenter(arena) ?? bounds.GetCenter();
        var direction = AimDirection(from, soul);
        SpanWarning(bounds, from, direction, out var back, out var fore);
        line?.Set(back, fore);
        var committed = false;
        try
        {
            var elapsed = 0f;
            while (elapsed < TrackSeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!DanmakuRubyRaiderSession.Alive(enemy, field))
                    return false;

                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                elapsed += dt;
                actor.TickGhosts(dt);
                from = actor.CenterField(bounds);
                soul = DanmakuRubyRaiderSession.TrySoulCenter(arena) ?? soul;
                direction = AimDirection(from, soul);
                SpanWarning(bounds, from, direction, out back, out fore);
                line?.Set(back, fore);
            }

            // 固定：停掉跟踪循环，再响一次直线预警，线不再跟着灵魂。
            DanmakuCombatSounds.StopKnightRotatingLine();
            DanmakuCombatSounds.PlayAlert();
            line?.ShowLocked();
            committed = true;

            var held = 0f;
            while (held < LockedHoldSeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!DanmakuRubyRaiderSession.Alive(enemy, field))
                    return false;

                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                held += dt;
                actor.TickGhosts(dt);
            }
        }
        finally
        {
            line?.Dispose();
            DanmakuCombatSounds.StopKnightRotatingLine();
        }

        if (!committed || !DanmakuRubyRaiderSession.Alive(enemy, field))
            return false;

        if (from.DistanceTo(fore) < 48f)
            fore = EndPastBox(bounds, from, direction);

        TaskHelper.RunSafely(CreatureCmd.TriggerAnim(enemy.Creature, "Attack", 0.08f));
        DanmakuCombatSounds.PlayKnightCut();
        var bullet = DanmakuRubyRaiderBullets.CreateDash(from, direction.Angle(), damage);
        if (field.Spawn(bullet, enemy) == null)
            return false;

        var distance = from.DistanceTo(fore);
        var duration = Mathf.Clamp(distance / DashSpeed, DashMinSeconds, DashMaxSeconds);
        var traveled = 0f;
        var sinceGhost = 0f;
        actor.LeaveAfterimage(direction);
        while (traveled < duration)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!DanmakuRubyRaiderSession.Alive(enemy, field))
                return false;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            traveled += dt;
            var t = Mathf.Clamp(traveled / duration, 0f, 1f);
            var point = from.Lerp(fore, t);
            actor.Place(point);
            DanmakuRubyRaiderBullets.SetPose(bullet, point, direction.Angle());
            sinceGhost += dt;
            while (sinceGhost >= GhostSpacingSeconds)
            {
                sinceGhost -= GhostSpacingSeconds;
                actor.LeaveAfterimage(direction);
            }

            actor.TickGhosts(dt);
        }

        bullet.Consumed = true;
        actor.Place(fore);
        actor.LeaveAfterimage(direction);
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

    private static Vector2 AimDirection(Vector2 from, Vector2 to)
    {
        var direction = to - from;
        return direction.LengthSquared() < 4f ? Vector2.Left : direction.Normalized();
    }

    /// <summary>
    /// 贯穿直线：两端落在战斗框外沿攻击轴上，灵魂只决定方向，不是线段终点。
    /// 和 <see cref="DanmakuTrajectoryWarning"/> 的横竖线一样穿出整框，只是方向跟着刺客和灵魂。
    /// </summary>
    private static void SpanWarning(Rect2 bounds, Vector2 origin, Vector2 direction, out Vector2 back, out Vector2 fore)
    {
        var dir = direction.LengthSquared() < 1e-6f ? Vector2.Left : direction.Normalized();
        var box = Expand(bounds, 24f);
        if (!TryClipSegment(box, origin, dir, out var hitBack, out var hitFore))
        {
            var reach = box.Size.Length() + 48f;
            back = origin - dir * 48f;
            fore = origin + dir * reach;
            return;
        }

        var behind = origin - dir * 36f;
        back = (behind - origin).Dot(dir) < (hitBack - origin).Dot(dir) ? behind : hitBack;
        fore = hitFore + dir * 12f;
    }

    private static Rect2 Expand(Rect2 bounds, float margin) =>
        new(bounds.Position - new Vector2(margin, margin), bounds.Size + new Vector2(margin * 2f, margin * 2f));

    private static bool TryClipSegment(Rect2 box, Vector2 origin, Vector2 dir, out Vector2 back, out Vector2 fore)
    {
        var tMin = float.NegativeInfinity;
        var tMax = float.PositiveInfinity;
        var max = box.Position + box.Size;
        if (!ClipAxis(origin.X, dir.X, box.Position.X, max.X, ref tMin, ref tMax)
            || !ClipAxis(origin.Y, dir.Y, box.Position.Y, max.Y, ref tMin, ref tMax))
        {
            back = fore = origin;
            return false;
        }

        back = origin + dir * tMin;
        fore = origin + dir * tMax;
        return true;
    }

    private static bool ClipAxis(float origin, float dir, float min, float max, ref float tMin, ref float tMax)
    {
        const float eps = 0.0001f;
        if (Mathf.Abs(dir) < eps)
            return origin >= min && origin <= max;

        var t1 = (min - origin) / dir;
        var t2 = (max - origin) / dir;
        if (t1 > t2)
            (t1, t2) = (t2, t1);

        if (t1 > tMin)
            tMin = t1;
        if (t2 < tMax)
            tMax = t2;
        return tMax >= tMin;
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

    private sealed class WarningLine : IDisposable
    {
        private readonly Line2D _glow;
        private readonly Line2D _core;

        private WarningLine(Line2D glow, Line2D core)
        {
            _glow = glow;
            _core = core;
        }

        internal static WarningLine? TryCreate(Control parent)
        {
            if (!GodotObject.IsInstanceValid(parent))
                return null;

            var glow = MakeLine("RubyKillshotWarningGlow", 7f, new Color(1f, 0.14f, 0.1f, 0.32f));
            var core = MakeLine("RubyKillshotWarning", 2.4f, new Color(1f, 0.22f, 0.16f, 0.95f));
            parent.AddChildSafely(glow);
            parent.AddChildSafely(core);
            return new WarningLine(glow, core);
        }

        internal void Set(Vector2 start, Vector2 end)
        {
            _glow.Points = [start, end];
            _core.Points = [start, end];
        }

        /// <summary>线已经不跟灵魂，加粗，方便在空档里读出落点。</summary>
        internal void ShowLocked()
        {
            _glow.Width = 11f;
            _glow.DefaultColor = new Color(1f, 0.2f, 0.12f, 0.5f);
            _core.Width = 3.6f;
            _core.DefaultColor = new Color(1f, 0.05f, 0.03f, 1f);
        }

        public void Dispose()
        {
            if (GodotObject.IsInstanceValid(_glow))
                _glow.QueueFree();
            if (GodotObject.IsInstanceValid(_core))
                _core.QueueFree();
        }

        private static Line2D MakeLine(string name, float width, Color color) =>
            new()
            {
                Name = name,
                ZIndex = 3,
                Width = width,
                DefaultColor = color,
                Antialiased = true,
                BeginCapMode = Line2D.LineCapMode.Round,
                EndCapMode = Line2D.LineCapMode.Round,
            };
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

        /// <summary>
        /// 骑士身体残影。对照 <c>obj_knight_enemy</c> Draw_0 和
        /// <c>obj_roaringknight_quickslash_attack</c> Draw_0 的 <c>scr_afterimage</c>：
        /// 复制当前精灵和帧，<c>image_alpha = 0.6</c>，<c>fadeSpeed = 0.02</c>（30 帧），
        /// <c>hspeed = 2</c>。这里的滑移沿着突进方向，好让残影跟着位移走。
        /// 淡出是 <c>obj_afterimage</c> Step 的 <c>image_alpha -= fadeSpeed</c>，没有先停住再淡。
        /// 骨架重挂和 <see cref="DanmakuCeremonialBeastRig"/> 的分身一样，避免复制出来是空的。
        /// </summary>
        internal void LeaveAfterimage(Vector2 direction)
        {
            var body = TryDuplicateBody();
            if (body == null)
                return;

            var drift = direction.LengthSquared() < 1e-6f ? Vector2.Right : direction.Normalized();
            _ghosts.Add(new Ghost(body, drift));
        }

        /// <summary>
        /// 复制刺客当前的身体，冻在这一帧。颜色用身体自己的，只把 alpha 收到 0.6。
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
                var tint = _visuals.Modulate;
                copy.Modulate = new Color(tint.R, tint.G, tint.B, KnightGhostAlpha);
                ClearUniqueNames(copy, 0);
                StripCopiedScript(copy);
                parent.AddChildSafely(copy);
                var bodyIndex = _visuals.GetIndex();
                if (bodyIndex >= 0)
                    parent.MoveChild(copy, Math.Min(bodyIndex, parent.GetChildCount() - 1));

                copy.GlobalTransform = transform;
                copy.TopLevel = true;
                copy.GlobalTransform = transform;
                QuietDrivers(copy, 0);
                var spine = FindSpineSprite(copy, 0);
                if (spine != null)
                {
                    // 父节点停脚本，Spine 自己还要刷新网格，否则残影是空的。
                    spine.ProcessMode = Node.ProcessModeEnum.Always;
                    ReseatSpineSkeleton(spine);
                    FreezePose(spine, pose);
                }

                return copy;
            }
            catch (Exception)
            {
                if (GodotObject.IsInstanceValid(copy))
                    copy.QueueFree();
                return null;
            }
        }

        /// <summary><c>obj_knight_enemy</c> 把残影 alpha 设成 0.6，不另染一色。</summary>
        private const float KnightGhostAlpha = 0.6f;

        /// <summary><c>fadeSpeed = 0.02</c>，按 30 帧，每秒掉 0.6。</summary>
        private const float KnightFadePerSecond = 0.02f * 30f;

        /// <summary><c>hspeed = 2</c> 像素/帧，按 30 帧。</summary>
        private const float KnightDriftPerSecond = 2f * 30f;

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
                // 姿态对不上时仍留着复制出来的全身。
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

        private static void StripCopiedScript(Node node)
        {
            try
            {
                if (node.GetScript().VariantType != Variant.Type.Nil)
                    node.SetScript(new Variant());
            }
            catch (Exception)
            {
                // 清不掉脚本就靠下面停掉动画播放器。
            }
        }

        private sealed class Ghost
        {
            private readonly Node2D _node;
            private readonly Vector2 _drift;
            private float _alpha;

            internal Ghost(Node2D node, Vector2 drift)
            {
                _node = node;
                _drift = drift;
                _alpha = node.Modulate.A;
            }

            internal bool Tick(float delta)
            {
                if (!GodotObject.IsInstanceValid(_node))
                    return true;

                _alpha -= KnightFadePerSecond * delta;
                _node.GlobalPosition += _drift * KnightDriftPerSecond * delta;
                var held = _node.Modulate;
                if (_alpha > 0f)
                {
                    _node.Modulate = held with { A = _alpha };
                    return false;
                }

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
