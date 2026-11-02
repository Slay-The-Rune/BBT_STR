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
/// 突进残影照骑士：冻住当前姿态，沿突进微滑，不到 1 秒淡尽并销毁。
/// 槽位网格不吃复制根的 Modulate，所以每份残影包进 <c>CanvasGroup</c>，淡的是合成结果，
/// 网格再挂一层只乘透明度的着色器。刺客立绘大，残影压暗偏红，并落在身体后面一截。
/// 刺客本体和残影都钉到战斗框之上，残影画在身体后面。招式结束还原层级。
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
    /// 骑士 Draw_0 是 <c>aetimer % 4 == 0</c>。突进只有大约 0.6 秒，按 4 帧一份沿路径只剩四五张，看起来像没有。
    /// 每 2 帧一份，拖影才连得上。淡出、压暗和微滑写在残影自己的寿命里，不靠把间隔再拉开。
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
        private readonly List<ulong> _doomed = [];
        private readonly Callable _preDraw;
        private readonly Dictionary<ulong, LayerHome> _layerHomes = new();
        private readonly List<ClipHome> _clipHomes = [];
        private int _liftZ;
        private bool _lifted;
        private bool _clipsOpened;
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
        /// 蛇行伙伴把 <c>NCreature.ZIndex</c> 加 1 就能压框，是因为立绘像素跟这个节点走。
        /// 刺客的像素在 Spine 槽位网格上。<c>sort_slot_nodes</c> 每帧把 <c>ShowBehindParent</c> 打开，
        /// 网格还经常停在绝对 z=0，不继承父节点那一层，于是和房间末尾的战斗框打平，不透明内底后画盖住。
        /// 这里先让网格回到相对层级，继承角色节点那 +1。继承后仍不高于框的边和内底，才钉成绝对层级。
        /// 不用 <c>TopLevel</c>：那会把网格留在原来的画布上，残影是空的。
        /// </summary>
        internal void LiftAboveBox()
        {
            if (_lifted || _creature == null || !GodotObject.IsInstanceValid(_creature))
                return;

            _lifted = true;
            HoldAboveBox();
            ArmPreDraw();
        }

        internal void RestoreLayer()
        {
            _lifted = false;
            EnforceDoomed();
            foreach (var (id, home) in _layerHomes)
            {
                var obj = GodotObject.InstanceFromId(id);
                if (obj is not CanvasItem item || !GodotObject.IsInstanceValid(item))
                    continue;
                if (IsGhostNode(item))
                    continue;

                item.ZIndex = home.Z;
                item.ZAsRelative = home.Relative;
                item.ShowBehindParent = home.Behind;
            }

            _layerHomes.Clear();
            foreach (var home in _clipHomes)
            {
                var obj = GodotObject.InstanceFromId(home.Id);
                if (obj is not CanvasItem item || !GodotObject.IsInstanceValid(item))
                    continue;

                item.ClipChildren = home.Children;
                if (home.IsControl && item is Control control)
                    control.ClipContents = home.Contents;
            }

            _clipHomes.Clear();
            _clipsOpened = false;
            if (_ghosts.Count == 0 && _doomed.Count == 0)
                DisarmPreDraw();
            else
                ArmPreDraw();
        }

        /// <summary>
        /// 骑士身体残影。对照 <c>scr_afterimage</c>、<c>obj_afterimage</c> Step（<c>image_alpha -= fadeSpeed</c>，小于 0 就 <c>instance_destroy</c>）、
        /// <c>obj_knight_enemy</c> Draw_0 和 <c>obj_roaringknight_quickslash_attack</c> Draw_0：
        /// 复制当前精灵和帧，冻住，沿前进方向滑，淡出中途不回升。
        /// 骑士那组数是 <c>image_alpha = 0.6</c>、<c>fadeSpeed = 0.02</c>、<c>hspeed = 2</c>，立绘只有几十像素。
        /// 刺客这张立绘大得多，原样会叠成一串不透明贴纸；这里改成压暗的尾迹，寿命短于 1 秒。
        /// 复制体已经有自己的骨架就不要清空：先写成 nil 再写回同一份资源时，setter 直接返回，网格被拆掉后补不回来。
        /// 只有还空着、或和真身握着同一份骨架时，才重挂。重挂走 <c>on_skeleton_data_changed</c>，资源先留着。
        /// </summary>
        internal void LeaveAfterimage(Vector2 direction)
        {
            var drift = direction.LengthSquared() < 1e-6f ? Vector2.Right : direction.Normalized();
            var ghost = TrySpawnGhost(drift);
            if (ghost != null)
                _ghosts.Add(ghost);
        }

        /// <summary>
        /// 复制刺客当前的身体，冻在这一帧。根节点的 alpha 保持 1，淡出写在每张画布自己的 <c>SelfModulate</c> 上。
        /// 残影挂在身体同一父节点、排在身体前面，跟着被抬起的那一层，画在人后面但仍在框上。
        /// 出生时先退到突进反方向，避免和本体叠成一张贴纸。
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

            CanvasGroup? group = null;
            try
            {
                copy.Name = "RubyAssassinAfterimageBody";
                ClearUniqueNames(copy, 0);
                if (copy.TopLevel)
                    copy.TopLevel = false;
                if (copy.ShowBehindParent)
                    copy.ShowBehindParent = false;
                copy.Visible = true;
                if (copy.ClipChildren != CanvasItem.ClipChildrenMode.Disabled)
                    copy.ClipChildren = CanvasItem.ClipChildrenMode.Disabled;
                // 身体颜色留在槽位贴图上。复制根保持白，避免和合成层再乘一次。
                copy.Modulate = Colors.White;
                copy.SelfModulate = Colors.White;

                // 进树和重挂骨架都会新建槽位网格。先记下场上已有的，后面只认这一份多出来的。
                var scene = NCombatRoom.Instance?.SceneContainer;
                var meshesBefore = new HashSet<ulong>();
                TryCollectSlotIds(scene, meshesBefore);

                group = new CanvasGroup
                {
                    Name = "RubyAssassinAfterimage",
                    FitMargin = 512f,
                    ClearMargin = 512f,
                    Modulate = GhostTint(GhostStartAlpha),
                    SelfModulate = Colors.White,
                };
                try
                {
                    group.SetMeta(GhostMeta, (long)group.GetInstanceId());
                }
                catch (Exception)
                {
                    // 标记写不上时仍靠名字 RubyAssassinAfterimage 扫掉。
                }

                parent.AddChildSafely(group);
                var bodyIndex = _visuals.GetIndex();
                if (bodyIndex >= 0)
                    parent.MoveChild(group, Math.Min(bodyIndex, parent.GetChildCount() - 1));

                // 合成层占住立绘的世界变换，复制体本地归零，子节点仍是原来的局部姿态。
                group.GlobalTransform = transform;
                group.AddChildSafely(copy);
                copy.Position = Vector2.Zero;
                copy.Rotation = 0f;
                copy.Scale = Vector2.One;

                QuietDrivers(copy, 0);
                var spine = FindSpineSprite(copy, 0);
                if (spine != null && !IsLivePortrait(spine))
                {
                    spine.ProcessMode = Node.ProcessModeEnum.Always;
                    if (spine is CanvasItem spineItem)
                    {
                        spineItem.Visible = true;
                        if (spineItem.ShowBehindParent)
                            spineItem.ShowBehindParent = false;
                    }

                    // 进树并且可见之后再重挂。update_skeleton 在不在树上时直接返回，网格顶点是空的。
                    var liveId = SkeletonId(live);
                    if (!OwnsSkeleton(spine, liveId))
                        ReseatCopySkeleton(spine, liveId, skeleton);
                    if (OwnsSkeleton(spine, liveId))
                    {
                        CopySkin(live, spine);
                        FreezePose(spine, pose);
                    }
                }
                else
                {
                    spine = null;
                }

                StripScripts(copy, 0);
                copy.Visible = true;
                ClearTopLevel(group, 0);
                // 退到突进反方向，残影像被抛在身后的尾迹，而不是贴在本体上的第二个人。
                group.GlobalPosition -= drift * GhostWakePixels;
                HoldAboveBox();
                PinAboveBox(group);

                var bornMeshes = new List<ulong>();
                try
                {
                    var meshesAfter = new HashSet<ulong>();
                    TryCollectSlotIds(scene, meshesAfter);
                    foreach (var id in meshesAfter)
                    {
                        if (meshesBefore.Contains(id))
                            continue;

                        var obj = GodotObject.InstanceFromId(id);
                        if (obj is not Node meshNode || IsLivePortrait(meshNode))
                            continue;

                        bornMeshes.Add(id);
                    }
                }
                catch (Exception)
                {
                    // 对不上新网格也没关系，合成层下面的节点仍会在涂色时记下来。
                }

                return new Ghost(this, group, copy, drift, spine, skeleton, pose, SkeletonId(live), bornMeshes);
            }
            catch (Exception)
            {
                if (group != null && GodotObject.IsInstanceValid(group))
                    group.QueueFree();
                else if (GodotObject.IsInstanceValid(copy))
                    copy.QueueFree();
                return null;
            }
        }

        /// <summary>
        /// 从出现到销毁。短于刺穿停顿（0.70 秒）和回位（1.02 秒），去程在对面站定的那一拍里淡完。
        /// 硬卡在 1 秒以内，场上不留半透明身体。
        /// </summary>
        private const float GhostLifeSeconds = 0.62f;

        /// <summary>
        /// 墙上时钟停住时的硬顶。30 帧在 60 帧环境下约半秒，在 30 帧环境下正好 1 秒，不会一直挂着。
        /// </summary>
        private const int GhostMaxFrames = 30;

        /// <summary>最新一张的透明度。压暗之后要够实，轮廓才立得住，后面再迅速收掉。</summary>
        private const float GhostStartAlpha = 0.92f;

        /// <summary>
        /// 沿突进滑。骑士是 2 像素/帧，精灵只有几十像素；刺客立绘大得多，2 像素看不出在动，像钉死的贴纸。
        /// 4.5 像素/帧仍是微滑，尾迹会离开落点，不会自己跑掉。
        /// </summary>
        private const float GhostDriftPerSecond = 4.5f * 30f;

        /// <summary>出生时退到身体后面的距离。和每 2 帧一份的间距差不多，第一张就落在尾迹上。</summary>
        private const float GhostWakePixels = 40f;

        /// <summary>刚出现时略胀一圈，淡的过程中收回原大。冲击在出手的一瞬间，不是越来越糊。</summary>
        private const float GhostScaleStart = 1.045f;

        /// <summary>
        /// 压暗并偏深红，乘在身体颜色上。网格形状还在，只是不再是一张半透明的原色拷贝。
        /// </summary>
        private const float GhostTintR = 0.84f;

        private const float GhostTintG = 0.46f;

        private const float GhostTintB = 0.52f;

        /// <summary>脱落的槽位网格靠这个标记找回。真身不会写。</summary>
        private const string GhostMeta = "_bbt_killshot_ghost";

        /// <summary>
        /// 骑士是线性每帧减 0.02，从 0.6 减到 0 要整整 1 秒。每 2 帧一张时，线性会叠成一条雾。
        /// 幂曲线开头留得住轮廓，后半段收干净。到期就是 0，不留一层几乎看不见的皮。
        /// </summary>
        private static float GhostFadeAlpha(float age)
        {
            if (age >= GhostLifeSeconds)
                return 0f;

            var remain = 1f - Mathf.Clamp(age / GhostLifeSeconds, 0f, 1f);
            return GhostStartAlpha * Mathf.Pow(remain, 1.7f);
        }

        private static Color GhostTint(float alpha) => new(GhostTintR, GhostTintG, GhostTintB, alpha);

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
        /// 复制体和真身不是同一份骨架才算能冻姿态。握着同一份时去改 time scale 会把真身一起停住。
        /// <paramref name="liveId"/> 为 0 时只要复制体自己有骨架就算。
        /// </summary>
        private static bool OwnsSkeleton(Node sprite, ulong liveId)
        {
            var copyId = SkeletonId(sprite);
            if (copyId == 0)
                return false;

            return liveId == 0 || copyId != liveId;
        }

        private static ulong SkeletonId(GodotObject? spine)
        {
            try
            {
                if (spine == null || !GodotObject.IsInstanceValid(spine) || !spine.HasMethod("get_skeleton"))
                    return 0;

                var skel = spine.Call("get_skeleton");
                if (skel.VariantType != Variant.Type.Object)
                    return 0;

                var obj = skel.AsGodotObject();
                return obj == null || !GodotObject.IsInstanceValid(obj) ? 0 : obj.GetInstanceId();
            }
            catch (Exception)
            {
                return 0;
            }
        }

        /// <summary>
        /// 复制进树后网格仍空，或和真身共用骨架时才重挂。
        /// 先留着资源调 <c>on_skeleton_data_changed</c>（setter 发现资源没变会直接返回，这个回调不会）。
        /// 仍没有自己的骨架时，才把资源写成 nil 再写回。nil 写在前面会把实例化时已经建好的网格拆掉。
        /// </summary>
        private static void ReseatCopySkeleton(Node sprite, ulong liveId, Variant res)
        {
            try
            {
                if (res.VariantType == Variant.Type.Object && res.AsGodotObject() != null)
                    sprite.Set("skeleton_data_res", res);
            }
            catch (Exception)
            {
                // 资源写不进去就靠下面的回调，用节点上已经有的那份。
            }

            try
            {
                if (sprite.HasMethod("on_skeleton_data_changed"))
                    sprite.Call("on_skeleton_data_changed");
            }
            catch (Exception)
            {
                // 回调没有绑出来时再走 nil 写回。
            }

            if (OwnsSkeleton(sprite, liveId))
                return;

            try
            {
                sprite.Set("skeleton_data_res", default(Variant));
            }
            catch (Exception)
            {
                // 清不掉也继续写回。
            }

            try
            {
                if (res.VariantType == Variant.Type.Object && res.AsGodotObject() != null)
                    sprite.Set("skeleton_data_res", res);
            }
            catch (Exception)
            {
                // 写不回去就留着进树时自己建的骨架。
            }

            try
            {
                if (sprite.HasMethod("on_skeleton_data_changed"))
                    sprite.Call("on_skeleton_data_changed");
            }
            catch (Exception)
            {
                // 重建失败时残影这一帧没有身体，下一帧再试。
            }

            if (!OwnsSkeleton(sprite, liveId))
                return;

            try
            {
                if (sprite.HasMethod("update_skeleton"))
                    sprite.Call("update_skeleton", 0f);
            }
            catch (Exception)
            {
                // 顶点没填上时下一帧内部 process 还会再画一次。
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
            if (!_lifted)
                return;

            _liftZ = BoxTopZ() + 1;
            if (_creature != null && GodotObject.IsInstanceValid(_creature))
            {
                OpenAncestorClips(_creature);
                if (_creature is CanvasItem canvas)
                    LiftPartnerStyle(canvas);
            }

            // 只钉立绘和槽位网格。意图、血条仍跟角色节点走，不被绝对层级甩到顶栏上。
            if (_visuals != null && GodotObject.IsInstanceValid(_visuals))
                PinTree(_visuals, 0);

            if (LiveSpine() is Node spine && GodotObject.IsInstanceValid(spine))
                PinTree(spine, 0);

            foreach (var ghost in _ghosts)
                ghost.Pin();
        }

        /// <summary>和蛇行伙伴一样，角色节点相对层级 +1。像素不继承这一层时，下面再把网格钉成绝对层级。</summary>
        private void LiftPartnerStyle(CanvasItem canvas)
        {
            Remember(canvas);
            var home = _layerHomes[canvas.GetInstanceId()];
            var z = home.Z + 1;
            if (canvas.ZAsRelative != home.Relative)
                canvas.ZAsRelative = home.Relative;
            if (canvas.ShowBehindParent)
                canvas.ShowBehindParent = false;
            if (canvas.ZIndex != z)
                canvas.ZIndex = z;
        }

        /// <summary>
        /// 框和边、内底的有效 z。相对 z 沿 CanvasItem 父链相加，到第一个绝对 z 停。
        /// 魂、预警线、子弹不参与，那些是框里的玩法层，不是把立绘盖住的那一层。
        /// </summary>
        private static int BoxTopZ()
        {
            var arena = DanmakuArenaHost.Arena;
            if (arena == null || !GodotObject.IsInstanceValid(arena.Node))
                return 0;

            var top = EffectiveZ(arena.Node);
            foreach (var child in arena.Node.GetChildren())
            {
                if (!GodotObject.IsInstanceValid(child) || child is not CanvasItem canvas)
                    continue;

                if (IsPlayfieldOverlay(child))
                    continue;

                top = Math.Max(top, EffectiveZ(canvas));
                foreach (var grand in child.GetChildren())
                {
                    if (!GodotObject.IsInstanceValid(grand) || grand is not CanvasItem item || IsPlayfieldOverlay(grand))
                        continue;

                    top = Math.Max(top, EffectiveZ(item));
                    foreach (var great in grand.GetChildren())
                    {
                        if (great is CanvasItem deep && GodotObject.IsInstanceValid(deep) && !IsPlayfieldOverlay(great))
                            top = Math.Max(top, EffectiveZ(deep));
                    }
                }
            }

            return top;
        }

        /// <summary>魂、预警线和子弹叠在框内，不拿它们的 z 当框高，避免为了压框把立绘抬到顶栏上。</summary>
        private static bool IsPlayfieldOverlay(Node node)
        {
            var name = node.Name.ToString();
            return name == "BulletField"
                || name == "TrajectoryWarning"
                || name.StartsWith("Soul_", StringComparison.Ordinal);
        }

        private static int EffectiveZ(CanvasItem item)
        {
            var z = item.ZIndex;
            if (!item.ZAsRelative)
                return z;

            var guard = 0;
            Node? parent = item.GetParent();
            while (parent != null && guard++ < 16)
            {
                if (parent is CanvasItem canvas)
                {
                    z += canvas.ZIndex;
                    if (!canvas.ZAsRelative)
                        break;
                }

                parent = parent.GetParent();
            }

            return z;
        }

        private void OpenAncestorClips(Node start)
        {
            if (_clipsOpened)
                return;

            _clipsOpened = true;
            var guard = 0;
            for (Node? node = start; node != null && guard++ < 12; node = node.GetParent())
            {
                if (node is not CanvasItem item || !GodotObject.IsInstanceValid(item))
                    continue;

                var contents = node is Control control && control.ClipContents;
                var children = item.ClipChildren;
                if (!contents && children == CanvasItem.ClipChildrenMode.Disabled)
                    continue;

                if (contents && node is Control clipped)
                    clipped.ClipContents = false;
                if (children != CanvasItem.ClipChildrenMode.Disabled)
                    item.ClipChildren = CanvasItem.ClipChildrenMode.Disabled;

                _clipHomes.Add(new ClipHome
                {
                    Id = item.GetInstanceId(),
                    Contents = contents,
                    IsControl = node is Control,
                    Children = children,
                });
            }
        }

        private void PinTree(Node node, int depth)
        {
            if (depth > 12 || !GodotObject.IsInstanceValid(node))
                return;

            if (node is CanvasItem canvas)
            {
                var slot = IsSlotDraw(node) || node == _visuals;
                var buried = EffectiveZ(canvas) <= _liftZ - 1;
                if (slot || buried)
                    PinAboveBox(canvas);
                else if (canvas.ShowBehindParent)
                    RememberAndClearBehind(canvas);
            }

            foreach (var child in node.GetChildren())
            {
                if (GodotObject.IsInstanceValid(child))
                    PinTree(child, depth + 1);
            }
        }

        /// <summary>
        /// 先改回相对层级，让网格继承角色节点那一层（蛇行伙伴能压框的那条路）。
        /// 继承之后仍然不高于框，才改成绝对层级。绝对 z 会连顶栏一起盖住，所以只在相对层级不够时用。
        /// </summary>
        private void PinAboveBox(CanvasItem item)
        {
            if (!GodotObject.IsInstanceValid(item))
                return;

            Remember(item);
            if (item.ShowBehindParent)
                item.ShowBehindParent = false;

            if (!item.ZAsRelative)
            {
                item.ZAsRelative = true;
                if (item.ZIndex < -8 || item.ZIndex > 8)
                    item.ZIndex = 0;
            }

            if (EffectiveZ(item) > _liftZ - 1)
                return;

            item.ZAsRelative = false;
            if (item.ZIndex != _liftZ)
                item.ZIndex = _liftZ;
        }

        private void RememberAndClearBehind(CanvasItem item)
        {
            if (!item.ShowBehindParent)
                return;

            Remember(item);
            item.ShowBehindParent = false;
        }

        private void Remember(CanvasItem item)
        {
            var id = item.GetInstanceId();
            if (_layerHomes.ContainsKey(id))
                return;

            _layerHomes[id] = new LayerHome
            {
                Z = item.ZIndex,
                Relative = item.ZAsRelative,
                Behind = item.ShowBehindParent,
            };
        }

        private static bool IsSlotDraw(Node node)
        {
            try
            {
                var cls = node.GetClass();
                return cls is "SpineSprite" or "SpineMesh2D" or "MeshInstance2D" or "SpineSlotNode"
                    || node.IsClass("SpineSprite")
                    || node.IsClass("SpineMesh2D")
                    || node.IsClass("MeshInstance2D")
                    || node.IsClass("SpineSlotNode");
            }
            catch (Exception)
            {
                return false;
            }
        }

        private readonly struct LayerHome
        {
            internal int Z { get; init; }

            internal bool Relative { get; init; }

            internal bool Behind { get; init; }
        }

        private readonly struct ClipHome
        {
            internal ulong Id { get; init; }

            internal bool Contents { get; init; }

            internal bool IsControl { get; init; }

            internal CanvasItem.ClipChildrenMode Children { get; init; }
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
            if (!_lifted && _ghosts.Count == 0 && _doomed.Count == 0)
            {
                DisarmPreDraw();
                return;
            }

            if (_lifted)
                HoldAboveBox();

            // 画前再刷一次。异步等待若被时停挡住，残影仍按墙上的时间淡完并拆掉。
            for (var i = _ghosts.Count - 1; i >= 0; i--)
            {
                if (_ghosts[i].Tick(0f))
                    _ghosts.RemoveAt(i);
            }

            EnforceDoomed();
            if (!_lifted && _ghosts.Count == 0 && _doomed.Count == 0)
                DisarmPreDraw();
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

            EnforceDoomed();
        }

        internal void ClearGhosts()
        {
            for (var i = 0; i < _ghosts.Count; i++)
            {
                try
                {
                    _ghosts[i].Free();
                }
                catch (Exception)
                {
                    // 单张拆失败也不能挡住后面的还原。
                }
            }

            _ghosts.Clear();
            try
            {
                // 列表清空之后，父节点或 SceneContainer 里还挂着的标记网格一并拆掉。
                SweepDetachedGhosts();
            }
            catch (Exception)
            {
                // 扫残留失败也不能挡住招式结束时的层级还原。
            }
        }

        /// <summary>真身立绘及其子节点。残影绝不能写标记、改透明度或释放到这里。</summary>
        private bool IsLivePortrait(Node node)
        {
            if (_visuals == null || !GodotObject.IsInstanceValid(_visuals))
                return false;

            for (var guard = 0; node != null && guard < 18; guard++, node = node.GetParent())
            {
                if (node == _visuals)
                    return true;
            }

            return false;
        }

        private void SweepDetachedGhosts()
        {
            var room = NCombatRoom.Instance;
            SweepDetached(room, 0);
            SweepDetached(room?.SceneContainer, 0);
            SweepDetached(_creature, 0);
            SweepDetached(_visuals?.GetParent(), 0);
        }

        private void SweepDetached(Node? node, int depth)
        {
            if (depth > 18 || node == null || !GodotObject.IsInstanceValid(node))
                return;
            if (_visuals != null && node == _visuals)
                return;

            if (IsGhostNode(node))
            {
                if (!IsLivePortrait(node))
                    Doom(node);

                return;
            }

            var children = node.GetChildren();
            for (var i = 0; i < children.Count; i++)
            {
                if (GodotObject.IsInstanceValid(children[i]))
                    SweepDetached(children[i], depth + 1);
            }
        }

        private static bool HasGhostMeta(Node node)
        {
            try
            {
                return node.HasMeta(GhostMeta);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool IsGhostNode(Node node)
        {
            if (HasGhostMeta(node))
                return true;

            try
            {
                var name = node.Name.ToString();
                return name is "RubyAssassinAfterimage" or "RubyAssassinAfterimageBody" or "RubyAssassinAfterimageMesh";
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool IsMeshDraw(Node node)
        {
            try
            {
                var cls = node.GetClass();
                return cls is "SpineMesh2D" or "MeshInstance2D"
                    || node.IsClass("SpineMesh2D")
                    || node.IsClass("MeshInstance2D");
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// 网格着色器只乘透明度。合成层负责压暗。两条路分开，避免颜色乘两次变成一块黑。
        /// </summary>
        private static Shader? _ghostShader;

        private static Shader GhostShader()
        {
            if (_ghostShader != null && GodotObject.IsInstanceValid(_ghostShader))
                return _ghostShader;

            var shader = new Shader
            {
                Code =
                    "shader_type canvas_item;\n" +
                    "render_mode unshaded, blend_mix;\n" +
                    "uniform vec4 ghost_tint : source_color = vec4(1.0);\n" +
                    "void fragment() {\n" +
                    "    COLOR = texture(TEXTURE, UV) * ghost_tint;\n" +
                    "}\n",
            };
            _ghostShader = shader;
            return shader;
        }

        private void Doom(Node? node)
        {
            if (node == null || !GodotObject.IsInstanceValid(node) || IsLivePortrait(node))
                return;

            var id = node.GetInstanceId();
            var known = false;
            for (var i = 0; i < _doomed.Count; i++)
            {
                if (_doomed[i] != id)
                    continue;

                known = true;
                break;
            }

            if (!known)
                _doomed.Add(id);

            HideHard(node);
        }

        private void EnforceDoomed()
        {
            for (var i = _doomed.Count - 1; i >= 0; i--)
            {
                var obj = GodotObject.InstanceFromId(_doomed[i]);
                if (obj is not Node node || !GodotObject.IsInstanceValid(node))
                {
                    _doomed.RemoveAt(i);
                    continue;
                }

                if (IsLivePortrait(node))
                {
                    _doomed.RemoveAt(i);
                    continue;
                }

                HideHard(node);
            }
        }

        /// <summary>
        /// 不靠 <c>is CanvasItem</c>。扩展节点有时过不了这个转换，属性写上去等于没写，截图里就是原色实心。
        /// 可见性和 modulate 走方法调用，画布 RID 再写一次，然后排队释放。
        /// </summary>
        private void HideHard(Node node)
        {
            if (!GodotObject.IsInstanceValid(node) || IsLivePortrait(node))
                return;

            var clear = new Color(1f, 1f, 1f, 0f);
            try
            {
                if (node.HasMethod("set_visible"))
                    node.Call("set_visible", false);
                else
                    node.Set("visible", false);
            }
            catch (Exception)
            {
                // 没有 visible 的节点靠下面的释放。
            }

            try
            {
                if (node.HasMethod("set_modulate"))
                    node.Call("set_modulate", clear);
                else if (node is CanvasItem canvas)
                    canvas.Modulate = clear;
            }
            catch (Exception)
            {
                // modulate 写不进去时仍释放节点。
            }

            try
            {
                if (node.HasMethod("set_self_modulate"))
                    node.Call("set_self_modulate", clear);
            }
            catch (Exception)
            {
                // 自乘色没有就跳过。
            }

            try
            {
                if (node.HasMethod("get_canvas_item"))
                {
                    var rid = node.Call("get_canvas_item").AsRid();
                    if (rid.IsValid)
                        RenderingServer.CanvasItemSetModulate(rid, clear);
                }
            }
            catch (Exception)
            {
                // 拿不到画布 RID 时，节点释放仍然生效。
            }

            try
            {
                if (!node.IsQueuedForDeletion())
                    node.QueueFree();
            }
            catch (Exception)
            {
                // 释放失败时下一帧还会再藏一次。
            }
        }

        private static void TryCollectSlotIds(Node? node, HashSet<ulong> into)
        {
            if (node == null || !GodotObject.IsInstanceValid(node))
                return;

            try
            {
                CollectSlotIds(node, into, 0);
            }
            catch (Exception)
            {
                // 场景树扫不完就只跟踪复制根下面的网格。
            }
        }

        private static void CollectSlotIds(Node node, HashSet<ulong> into, int depth)
        {
            if (depth > 14 || !GodotObject.IsInstanceValid(node))
                return;

            if (IsSlotDraw(node))
                into.Add(node.GetInstanceId());

            var children = node.GetChildren();
            for (var i = 0; i < children.Count; i++)
            {
                if (GodotObject.IsInstanceValid(children[i]))
                    CollectSlotIds(children[i], into, depth + 1);
            }
        }

        /// <summary>顶层节点不继承父级的位移和 modulate，残影会空在原来的画布上。</summary>
        private static void ClearTopLevel(Node node, int depth)
        {
            if (depth > 12 || !GodotObject.IsInstanceValid(node))
                return;

            if (node is Node2D flat && flat.TopLevel)
            {
                try
                {
                    var xf = flat.IsInsideTree() ? flat.GlobalTransform : flat.Transform;
                    flat.TopLevel = false;
                    if (flat.IsInsideTree())
                        flat.GlobalTransform = xf;
                }
                catch (Exception)
                {
                    // 顶层拆不掉时，这张网格仍靠自己的 SelfModulate 淡出。
                }
            }

            var children = node.GetChildren();
            for (var i = 0; i < children.Count; i++)
            {
                if (GodotObject.IsInstanceValid(children[i]))
                    ClearTopLevel(children[i], depth + 1);
            }
        }

        private static void StripScripts(Node node, int depth)
        {
            if (depth > 8 || !GodotObject.IsInstanceValid(node))
                return;

            if (IsSlotDraw(node))
            {
                foreach (var child in node.GetChildren())
                {
                    if (GodotObject.IsInstanceValid(child))
                        StripScripts(child, depth + 1);
                }

                return;
            }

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
            private readonly AssassinActor _owner;
            private readonly CanvasGroup _group;
            private readonly Node2D _node;
            private readonly Node? _spine;
            private readonly Variant _skeleton;
            private readonly SpinePose _pose;
            private readonly Vector2 _drift;
            private readonly Vector2 _origin;
            private readonly Vector2 _baseScale;
            private readonly ulong _liveSkeletonId;
            private readonly ulong _bornMsec;
            private readonly List<ulong> _tracked = [];
            private ShaderMaterial? _shade;
            private float _fallbackAge;
            private ulong _lastFrame;
            private int _frames;
            private int _rebuilds;
            private bool _dead;

            internal Ghost(
                AssassinActor owner,
                CanvasGroup group,
                Node2D node,
                Vector2 drift,
                Node? spine,
                Variant skeleton,
                SpinePose pose,
                ulong liveSkeletonId,
                List<ulong> bornMeshes)
            {
                _owner = owner;
                _group = group;
                _node = node;
                _drift = drift;
                _spine = spine;
                _skeleton = skeleton;
                _pose = pose;
                _liveSkeletonId = liveSkeletonId;
                _origin = group.GlobalPosition;
                _baseScale = group.Scale;
                _bornMsec = Time.GetTicksMsec();
                _lastFrame = Engine.GetProcessFrames();
                for (var i = 0; i < bornMeshes.Count; i++)
                    Remember(bornMeshes[i]);

                // 进画面的第一帧就是尾迹，不要先闪一帧实心原色。
                Paint(GhostFadeAlpha(0f));
            }

            internal bool Tick(float delta)
            {
                if (_dead)
                    return true;

                if (!GodotObject.IsInstanceValid(_group))
                {
                    Free();
                    return true;
                }

                var age = Advance(delta);
                if (age >= GhostLifeSeconds || _frames >= GhostMaxFrames)
                {
                    Free();
                    return true;
                }

                if (delta > 0f)
                    TryKeepMesh();

                Place(age);
                Pin();
                Paint(GhostFadeAlpha(age));
                return false;
            }

            internal void Pin()
            {
                if (!GodotObject.IsInstanceValid(_group))
                    return;

                // 只抬合成层。子网格若改成绝对 z，会画出 CanvasGroup，合成层的淡出就罩不住。
                _owner.PinAboveBox(_group);
                KeepInGroup(_group, 0);
            }

            internal void Free()
            {
                if (_dead)
                    return;

                _dead = true;
                _owner.Doom(_group);
                _owner.Doom(_node);
                if (_spine != null)
                    _owner.Doom(_spine);

                for (var i = 0; i < _tracked.Count; i++)
                {
                    var obj = GodotObject.InstanceFromId(_tracked[i]);
                    if (obj is not Node node || !GodotObject.IsInstanceValid(node))
                        continue;
                    if (node == _group || _owner.IsLivePortrait(node))
                        continue;

                    _owner.Doom(node);
                }
            }

            /// <summary>
            /// 墙上的毫秒和累计的帧间隔取较老的那个。同一帧里异步 Tick 与画前回调各跑一次，
            /// 也不会把同一段时间加两次。另外数进程帧，时钟不动时最多三十帧也拆掉。
            /// </summary>
            private float Advance(float delta)
            {
                var frame = Engine.GetProcessFrames();
                if (frame != _lastFrame)
                {
                    _lastFrame = frame;
                    _frames++;
                }

                if (delta > 0f)
                    _fallbackAge += Mathf.Min(delta, 0.05f);

                var clockAge = (Time.GetTicksMsec() - _bornMsec) / 1000f;
                if (float.IsNaN(clockAge) || clockAge < 0f)
                    clockAge = 0f;

                return Mathf.Max(clockAge, _fallbackAge);
            }

            private void TryKeepMesh()
            {
                if (_rebuilds >= 8 || _spine == null || !GodotObject.IsInstanceValid(_spine))
                    return;
                if (_owner.IsLivePortrait(_spine) || OwnsSkeleton(_spine, _liveSkeletonId))
                    return;

                _rebuilds++;
                ReseatCopySkeleton(_spine, _liveSkeletonId, _skeleton);
                if (!OwnsSkeleton(_spine, _liveSkeletonId))
                    return;

                FreezePose(_spine, _pose);
                if (_spine is CanvasItem spineItem)
                    spineItem.Visible = true;
                ClearTopLevel(_spine, 0);
            }

            private void Place(float age)
            {
                try
                {
                    var t = Mathf.Clamp(age / GhostLifeSeconds, 0f, 1f);
                    var grow = Mathf.Lerp(GhostScaleStart, 1f, t);
                    _group.Scale = _baseScale * grow;
                    _group.GlobalPosition = _origin + _drift * (GhostDriftPerSecond * age);
                    _group.Visible = true;
                }
                catch (Exception)
                {
                    // 节点正要离开树时，位置写不进去也不把淡出打断。
                }
            }

            private void Paint(float alpha)
            {
                RememberTree(_group, 0);
                PullIntoGroup();
                KeepInGroup(_group, 0);
                ShadeTree(_group, new Color(1f, 1f, 1f, alpha), 0);

                if (!GodotObject.IsInstanceValid(_group))
                    return;

                // 合成层乘压暗和透明度。网格着色器再乘一遍 alpha：
                // 槽位网格忽略父级 modulate 时仍会淡，两条都生效时尾迹收得更快，不会留实心。
                var tint = GhostTint(alpha);
                _group.Modulate = tint;
                _group.SelfModulate = Colors.White;
                try
                {
                    var rid = _group.GetCanvasItem();
                    if (rid.IsValid)
                        RenderingServer.CanvasItemSetModulate(rid, tint);
                }
                catch (Exception)
                {
                    // 合成层属性已经写过，RID 失败不影响这一条。
                }
            }

            private void ShadeTree(Node node, Color alphaTint, int depth)
            {
                if (depth > 14 || !GodotObject.IsInstanceValid(node) || _owner.IsLivePortrait(node))
                    return;

                if (node != _group && IsMeshDraw(node))
                {
                    try
                    {
                        var mat = ShadeMaterial();
                        mat.SetShaderParameter("ghost_tint", alphaTint);
                        if (node.HasMethod("set_material"))
                            node.Call("set_material", mat);
                        else
                            node.Set("material", mat);

                        // 网格自己的颜色保持白，压暗只来自合成层，避免红通道乘两次。
                        if (node.HasMethod("set_self_modulate"))
                            node.Call("set_self_modulate", Colors.White);
                        if (node.HasMethod("set_modulate"))
                            node.Call("set_modulate", Colors.White);
                    }
                    catch (Exception)
                    {
                        // 这张网格挂不上着色器时，仍在合成层里面被一起淡掉。
                    }
                }

                var children = node.GetChildren();
                for (var i = 0; i < children.Count; i++)
                {
                    if (GodotObject.IsInstanceValid(children[i]))
                        ShadeTree(children[i], alphaTint, depth + 1);
                }
            }

            private ShaderMaterial ShadeMaterial()
            {
                if (_shade != null && GodotObject.IsInstanceValid(_shade))
                    return _shade;

                _shade = new ShaderMaterial { Shader = GhostShader() };
                return _shade;
            }

            private void KeepInGroup(Node node, int depth)
            {
                if (depth > 14 || !GodotObject.IsInstanceValid(node) || _owner.IsLivePortrait(node))
                    return;

                if (node != _group)
                {
                    try
                    {
                        if (node is CanvasItem canvas)
                        {
                            if (canvas.ShowBehindParent)
                                canvas.ShowBehindParent = false;
                            if (canvas.TopLevel)
                                canvas.TopLevel = false;
                            if (!canvas.ZAsRelative)
                            {
                                canvas.ZAsRelative = true;
                                canvas.ZIndex = 0;
                            }
                        }
                        else if (node is Node2D flat && flat.TopLevel)
                        {
                            flat.TopLevel = false;
                        }
                    }
                    catch (Exception)
                    {
                        // 层级收不回来时，着色器仍直接改这张网格的像素。
                    }
                }

                var children = node.GetChildren();
                for (var i = 0; i < children.Count; i++)
                {
                    if (GodotObject.IsInstanceValid(children[i]))
                        KeepInGroup(children[i], depth + 1);
                }
            }

            private void PullIntoGroup()
            {
                var home = _spine != null && GodotObject.IsInstanceValid(_spine) && !_owner.IsLivePortrait(_spine)
                    ? _spine
                    : _node;
                if (!GodotObject.IsInstanceValid(home))
                    return;

                for (var i = 0; i < _tracked.Count; i++)
                {
                    var obj = GodotObject.InstanceFromId(_tracked[i]);
                    if (obj is not Node node || !GodotObject.IsInstanceValid(node))
                        continue;
                    if (node == _group || node == _node || node == _spine || _owner.IsLivePortrait(node))
                        continue;
                    if (IsUnder(_group, node) || !IsMeshDraw(node))
                        continue;

                    try
                    {
                        var parent = node.GetParent();
                        if (parent == null)
                            continue;

                        var hasXf = node is Node2D && node.IsInsideTree();
                        var xf = hasXf ? ((Node2D)node).GlobalTransform : default;
                        parent.RemoveChild(node);
                        home.AddChild(node);
                        if (hasXf && node is Node2D placed && placed.IsInsideTree())
                            placed.GlobalTransform = xf;
                        node.Name = "RubyAssassinAfterimageMesh";
                    }
                    catch (Exception)
                    {
                        // 拉不回来就在释放时按标记拆掉。
                    }
                }
            }

            private void RememberTree(Node node, int depth)
            {
                if (depth > 14 || !GodotObject.IsInstanceValid(node) || _owner.IsLivePortrait(node))
                    return;

                Remember(node.GetInstanceId());
                var children = node.GetChildren();
                for (var i = 0; i < children.Count; i++)
                {
                    if (GodotObject.IsInstanceValid(children[i]))
                        RememberTree(children[i], depth + 1);
                }
            }

            private void Remember(ulong id)
            {
                if (id == 0)
                    return;

                for (var i = 0; i < _tracked.Count; i++)
                {
                    if (_tracked[i] == id)
                        return;
                }

                var obj = GodotObject.InstanceFromId(id);
                if (obj is not Node node || !GodotObject.IsInstanceValid(node) || _owner.IsLivePortrait(node))
                    return;

                _tracked.Add(id);
                try
                {
                    node.SetMeta(GhostMeta, (long)id);
                }
                catch (Exception)
                {
                    // 标记写不上就靠它仍挂在合成层下面，释放时一起走。
                }
            }

            private static bool IsUnder(Node ancestor, Node node)
            {
                for (var guard = 0; node != null && guard < 18; guard++, node = node.GetParent())
                {
                    if (node == ancestor)
                        return true;
                }

                return false;
            }
        }
    }
}
