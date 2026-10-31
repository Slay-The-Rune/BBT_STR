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
/// 线用 <see cref="DanmakuTrajectoryWarning"/> 的通用红线和 <c>alert.wav</c>。
/// 突进残影照骑士：复制当前姿态，<c>image_alpha = 0.6</c>，每帧减 <c>0.02</c>，沿突进滑 2px/帧。
/// 刺客本体抬到战斗框之上，残影跟在同一层、画在身体后面。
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
    /// <c>obj_knight_enemy</c> 和 <c>obj_roaringknight_quickslash_attack</c> 的 Draw_0：
    /// <c>aetimer % 4 == 0</c> 才建残影。突进全程都盖，不是只在半程盖一次。
    /// </summary>
    private const float GhostSpacingSeconds = 4f / 30f;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, openDelay: DanmakuRubyRaiderPace.KillshotOpenSeconds);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, openDelay: DanmakuRubyRaiderPace.KillshotOpenSeconds);

    private static Task RunAsync(MonsterModel enemy, int damagePerBullet, float openDelay) =>
        DanmakuRubyRaiderSession.Run(enemy, async (arena, field, bounds) =>
        {
            var actor = AssassinActor.TryBind(enemy);
            actor.LiftAboveBox();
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
                actor.ClearGhosts();
                actor.SnapHome();
                actor.RestoreLayer();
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
        var line = DanmakuTrajectoryWarning.LiveLine.TryShow(arena.Interior);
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

            // 固定：线不再跟着灵魂。再响一次通用 alert，不换粗细，也不走旋转斩循环音。
            DanmakuCombatSounds.PlayAlert();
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
        }

        if (!committed || !DanmakuRubyRaiderSession.Alive(enemy, field))
            return false;

        if (from.DistanceTo(fore) < 48f)
            fore = EndPastBox(bounds, from, direction);

        TaskHelper.RunSafely(CreatureCmd.TriggerAnim(enemy.Creature, "Attack", 0.08f));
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

    private sealed class AssassinActor
    {
        private readonly NCreature? _creature;
        private readonly NCreatureVisuals? _rig;
        private readonly Node2D? _visuals;
        private readonly Node2D? _marker;
        private readonly Vector2 _home;
        private readonly Vector2 _centerOffsetGlobal;
        private readonly List<Ghost> _ghosts = [];
        private readonly Callable _preDraw;
        private int _homeZ;
        private bool _lifted;
        private bool _preDrawOn;

        private AssassinActor(
            NCreature? creature,
            NCreatureVisuals? rig,
            Node2D? visuals,
            Node2D? marker,
            Vector2 home,
            Vector2 centerOffsetGlobal)
        {
            _creature = creature;
            _rig = rig;
            _visuals = visuals;
            _marker = marker;
            _home = home;
            _centerOffsetGlobal = centerOffsetGlobal;
            _preDraw = Callable.From(OnPreDraw);
        }

        internal static AssassinActor TryBind(MonsterModel enemy)
        {
            var creature = NCombatRoom.Instance?.GetCreatureNode(enemy.Creature);
            var rig = creature?.Visuals;
            var visuals = rig as Node2D;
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

            return new AssassinActor(creature, rig, visuals, marker, home, offset);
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
        /// 框挂在房间末尾、同级 Z 为 0，后画的会盖住立绘。和蛇行伙伴压框一样，把整只抬一层。
        /// 槽位网格的 <c>ShowBehindParent</c> 会把像素送回框下，绘制前清掉。
        /// 不用 <c>TopLevel</c>：那会把网格留在原来的画布上，残影是空的。
        /// </summary>
        internal void LiftAboveBox()
        {
            if (_lifted || _creature is not CanvasItem canvas || !GodotObject.IsInstanceValid(canvas))
                return;

            _homeZ = canvas.ZIndex;
            canvas.ZIndex = _homeZ + 1;
            _lifted = true;
            HoldAboveBox();
            ArmPreDraw();
        }

        internal void RestoreLayer()
        {
            DisarmPreDraw();
            if (_lifted && _creature is CanvasItem canvas && GodotObject.IsInstanceValid(canvas))
                canvas.ZIndex = _homeZ;

            _lifted = false;
        }

        /// <summary>
        /// 骑士身体残影。对照 <c>scr_afterimage</c>、<c>obj_afterimage</c> Step、
        /// <c>obj_knight_enemy</c> Draw_0 和 <c>obj_roaringknight_quickslash_attack</c> Draw_0：
        /// 复制当前精灵和帧，<c>image_alpha = 0.6</c>，<c>fadeSpeed = 0.02</c>，<c>hspeed = 2</c>。
        /// 滑移沿着突进方向。淡出是每帧减 alpha，没有先停住再淡。
        /// 骨架从真身那份资源强制重挂（先清空再写回），和 <see cref="DanmakuCeremonialBeastRig"/> 的分身同一条路。
        /// </summary>
        internal void LeaveAfterimage(Vector2 direction)
        {
            var drift = direction.LengthSquared() < 1e-6f ? Vector2.Right : direction.Normalized();
            var ghost = TrySpawnGhost(drift);
            if (ghost != null)
                _ghosts.Add(ghost);
        }

        /// <summary>
        /// 复制刺客当前的身体，冻在这一帧。颜色用身体自己的，只把 alpha 收到 0.6。
        /// 残影挂在身体同一父节点、排在身体前面，跟着被抬起的那一层，画在人后面但仍在框上。
        /// </summary>
        private Ghost? TrySpawnGhost(Vector2 drift)
        {
            if (_visuals == null || !GodotObject.IsInstanceValid(_visuals))
                return null;

            var parent = _visuals.GetParent();
            if (parent == null || !GodotObject.IsInstanceValid(parent))
                return null;

            var live = LiveSpine();
            var pose = ReadSpinePose(live);
            var skeleton = ReadSkeletonRes(live);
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
                copy.ZIndex = _visuals.ZIndex;
                copy.ZAsRelative = _visuals.ZAsRelative;
                if (copy.ShowBehindParent)
                    copy.ShowBehindParent = false;
                if (copy.TopLevel)
                    copy.TopLevel = false;

                ClearUniqueNames(copy, 0);
                StripScripts(copy, 0);
                parent.AddChildSafely(copy);
                var bodyIndex = _visuals.GetIndex();
                if (bodyIndex >= 0)
                    parent.MoveChild(copy, Math.Min(bodyIndex, parent.GetChildCount() - 1));

                copy.GlobalTransform = transform;
                QuietDrivers(copy, 0);
                var spine = FindSpineSprite(copy, 0);
                if (spine != null)
                {
                    spine.ProcessMode = Node.ProcessModeEnum.Always;
                    if (spine is CanvasItem spineItem)
                    {
                        spineItem.Visible = true;
                        if (spineItem.ShowBehindParent)
                            spineItem.ShowBehindParent = false;
                    }

                    ForceSkeleton(spine, skeleton);
                    CopySkin(live, spine);
                    FreezePose(spine, pose);
                }

                copy.Visible = true;
                ClearBehind(copy, 0);
                return new Ghost(copy, drift, spine, skeleton, pose);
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

        private static SpinePose ReadSpinePose(GodotObject? spine)
        {
            try
            {
                if (spine == null || !GodotObject.IsInstanceValid(spine) || !spine.HasMethod("get_animation_state"))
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
                if (spine.HasMethod("get_animation_state"))
                {
                    var state = spine.Call("get_animation_state").AsGodotObject();
                    if (state != null)
                    {
                        if (state.HasMethod("set_time_scale"))
                            state.Call("set_time_scale", 0f);

                        if (string.IsNullOrEmpty(pose.Name))
                        {
                            if (spine.HasMethod("update_skeleton"))
                                spine.Call("update_skeleton", 0f);
                            return;
                        }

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

        /// <summary>
        /// 复制体上的 <c>skeleton_data_res</c> 经常还指着同一份资源，setter 直接返回，网格是空的。
        /// 先清空再写回真身那份，强制重建。资源从活着的 Spine 读，不从复制体读。
        /// </summary>
        private static void ForceSkeleton(Node sprite, Variant res)
        {
            if (res.VariantType != Variant.Type.Object || res.AsGodotObject() == null)
                return;

            try
            {
                if (sprite.HasMethod("set_skeleton_data_res"))
                    sprite.Call("set_skeleton_data_res", default(Variant));
                else
                    sprite.Set("skeleton_data_res", default(Variant));
            }
            catch (Exception)
            {
                // 清空失败也继续写回真身那份资源。
            }

            try
            {
                if (sprite.HasMethod("set_skeleton_data_res"))
                    sprite.Call("set_skeleton_data_res", res);
                else
                    sprite.Set("skeleton_data_res", res);
            }
            catch (Exception)
            {
                // 写不回去就留着进树时自己建的骨架。
            }
        }

        private static Variant ReadSkeletonRes(GodotObject? spine)
        {
            if (spine == null || !GodotObject.IsInstanceValid(spine))
                return default;

            try
            {
                return spine.HasMethod("get_skeleton_data_res")
                    ? spine.Call("get_skeleton_data_res")
                    : spine.Get("skeleton_data_res");
            }
            catch (Exception)
            {
                return default;
            }
        }

        private static void CopySkin(GodotObject? source, Node dest)
        {
            if (source == null || !GodotObject.IsInstanceValid(source))
                return;

            try
            {
                if (!source.HasMethod("get_skeleton") || !dest.HasMethod("get_skeleton"))
                    return;

                var srcSkel = source.Call("get_skeleton").AsGodotObject();
                var dstSkel = dest.Call("get_skeleton").AsGodotObject();
                if (srcSkel == null || dstSkel == null || !srcSkel.HasMethod("get_skin"))
                    return;

                var skinVar = srcSkel.Call("get_skin");
                if (skinVar.VariantType != Variant.Type.Object)
                    return;

                var skin = skinVar.AsGodotObject();
                if (skin == null || !skin.HasMethod("get_name"))
                    return;

                var name = skin.Call("get_name").AsString();
                if (string.IsNullOrEmpty(name))
                    return;

                if (dstSkel.HasMethod("set_skin_by_name"))
                    dstSkel.Call("set_skin_by_name", name);
                else if (dstSkel.HasMethod("set_skin"))
                    dstSkel.Call("set_skin", skin);
            }
            catch (Exception)
            {
                // 皮肤对不上时仍用骨架默认皮。
            }
        }

        private static bool HasSkeleton(Node spine)
        {
            try
            {
                if (!spine.HasMethod("get_skeleton"))
                    return false;

                var skel = spine.Call("get_skeleton");
                return skel.VariantType == Variant.Type.Object && skel.AsGodotObject() != null;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private GodotObject? LiveSpine()
        {
            try
            {
                if (_rig?.SpineBody?.BoundObject is GodotObject bound && GodotObject.IsInstanceValid(bound))
                    return bound;
            }
            catch (Exception)
            {
                // 绑定包装不在时再按节点找。
            }

            return _visuals != null && GodotObject.IsInstanceValid(_visuals)
                ? FindSpineSprite(_visuals, 0)
                : null;
        }

        private static Node? FindSpineSprite(Node node, int depth)
        {
            if (depth > 6 || !GodotObject.IsInstanceValid(node))
                return null;

            if (node.GetClass() == "SpineSprite" || node.IsClass("SpineSprite"))
                return node;

            Node? methodMatch = node.HasMethod("set_skeleton_data_res") && node.HasMethod("update_skeleton")
                ? node
                : null;
            foreach (var child in node.GetChildren())
            {
                if (!GodotObject.IsInstanceValid(child))
                    continue;

                var found = FindSpineSprite(child, depth + 1);
                if (found != null)
                    return found;
            }

            return methodMatch;
        }

        private void HoldAboveBox()
        {
            if (_lifted && _creature is CanvasItem canvas && GodotObject.IsInstanceValid(canvas) && canvas.ZIndex != _homeZ + 1)
                canvas.ZIndex = _homeZ + 1;

            if (_visuals != null && GodotObject.IsInstanceValid(_visuals))
                ClearBehind(_visuals, 0);

            if (LiveSpine() is Node spine && GodotObject.IsInstanceValid(spine))
                ClearBehind(spine, 0);

            foreach (var ghost in _ghosts)
                ghost.ClearBehind();
        }

        private static void ClearBehind(Node node, int depth)
        {
            if (depth > 8 || !GodotObject.IsInstanceValid(node))
                return;

            if (node is CanvasItem canvas && canvas.ShowBehindParent)
                canvas.ShowBehindParent = false;

            foreach (var child in node.GetChildren())
            {
                if (GodotObject.IsInstanceValid(child))
                    ClearBehind(child, depth + 1);
            }
        }

        private void ArmPreDraw()
        {
            if (_preDrawOn)
                return;

            try
            {
                var server = Engine.GetSingleton("RenderingServer");
                if (server == null)
                    return;

                _preDrawOn = server.Connect("frame_pre_draw", _preDraw) == Error.Ok;
            }
            catch (Exception)
            {
                _preDrawOn = false;
            }
        }

        private void DisarmPreDraw()
        {
            if (!_preDrawOn)
                return;

            _preDrawOn = false;
            try
            {
                var server = Engine.GetSingleton("RenderingServer");
                if (server != null && server.IsConnected("frame_pre_draw", _preDraw))
                    server.Disconnect("frame_pre_draw", _preDraw);
            }
            catch (Exception)
            {
                // 卸钩失败也不能挡住复原。
            }
        }

        private void OnPreDraw()
        {
            if (!_lifted)
            {
                DisarmPreDraw();
                return;
            }

            HoldAboveBox();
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
            HoldAboveBox();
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

        private static void StripScripts(Node node, int depth)
        {
            if (depth > 8 || !GodotObject.IsInstanceValid(node))
                return;

            try
            {
                if (node.GetScript().VariantType != Variant.Type.Nil)
                    node.SetScript(new Variant());
            }
            catch (Exception)
            {
                // 清不掉脚本就靠下面停掉动画播放器。
            }

            foreach (var child in node.GetChildren())
            {
                if (GodotObject.IsInstanceValid(child))
                    StripScripts(child, depth + 1);
            }
        }

        private sealed class Ghost
        {
            private readonly Node2D _node;
            private readonly Node? _spine;
            private readonly Variant _skeleton;
            private readonly SpinePose _pose;
            private readonly Vector2 _drift;
            private float _alpha;
            private int _rebuilds;

            internal Ghost(Node2D node, Vector2 drift, Node? spine, Variant skeleton, SpinePose pose)
            {
                _node = node;
                _drift = drift;
                _spine = spine;
                _skeleton = skeleton;
                _pose = pose;
                _alpha = node.Modulate.A;
            }

            internal bool Tick(float delta)
            {
                if (!GodotObject.IsInstanceValid(_node))
                    return true;

                if (_rebuilds < 4
                    && _spine != null
                    && GodotObject.IsInstanceValid(_spine)
                    && !HasSkeleton(_spine))
                {
                    _rebuilds++;
                    ForceSkeleton(_spine, _skeleton);
                    FreezePose(_spine, _pose);
                }

                ClearBehind();
                _alpha -= KnightFadePerSecond * delta;
                _node.GlobalPosition += _drift * KnightDriftPerSecond * delta;
                var held = _node.Modulate;
                if (_alpha > 0f)
                {
                    _node.Modulate = held with { A = _alpha };
                    _node.Visible = true;
                    return false;
                }

                _node.QueueFree();
                return true;
            }

            internal void ClearBehind()
            {
                if (GodotObject.IsInstanceValid(_node))
                    AssassinActor.ClearBehind(_node, 0);
            }

            internal void Free()
            {
                if (GodotObject.IsInstanceValid(_node))
                    _node.QueueFree();
            }
        }
    }
}
