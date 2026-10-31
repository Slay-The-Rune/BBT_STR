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
/// 开场等待仍按原文 d=0 的 0.6:0.4、d≥1 的 0.4:0.6 比例，只是跟踪窗改成约 1 秒。
/// 突进留全身残影。刺穿后在对面站定，再出同款回刺预警。
/// </summary>
internal static class DanmakuRubyRaiderKillshotPattern
{
    internal const int PatternId = 38;

    /// <summary>预警线跟着灵魂走的时间。口述约 1 秒，两档一样，不把整回合都锁在灵魂上。</summary>
    private const float TrackSeconds = 1f;

    /// <summary>线固定之后、出招之前。灵魂约 300px/s，这段够横着离开贯穿线。</summary>
    private const float LockedHoldSeconds = 0.6f;

    /// <summary>刺穿后在对面站定。比原先一闪而过的突进长，残影来得及看清。</summary>
    private const float PierceHoldSeconds = 1.45f;

    /// <summary>回到原位。跟着整段节奏放慢，不再一拽就位。</summary>
    private const float SlideHomeSeconds = 0.9f;

    /// <summary>
    /// 突进速度。可玩区大约三百多像素宽，穿过去大约半秒多，能看见人过去。
    /// 下限避免短距离仍被收成一帧。
    /// </summary>
    private const float DashSpeed = 620f;

    private const float DashMinSeconds = 0.5f;

    private const float DashMaxSeconds = 0.9f;

    /// <summary>残影间距。620px/s 时大约每 28 像素一具，连成一道身体拖影。</summary>
    private const float GhostSpacingSeconds = 0.045f;

    /// <summary>d=0 原文开场:跟踪 = 0.6:0.4。跟踪改成 1 秒后，开场按同一比例拉长。</summary>
    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, openDelay: TrackSeconds * (0.6f / 0.4f));

    /// <summary>d≥1 原文开场:跟踪 = 0.4:0.6。跟踪仍是约 1 秒，开场更短。</summary>
    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, openDelay: TrackSeconds * (0.4f / 0.6f));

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
        var droppedMidSpine = false;
        actor.LeaveAfterimage(arena.Interior, from, direction, spine: true);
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
            if (sinceGhost >= GhostSpacingSeconds)
            {
                sinceGhost -= GhostSpacingSeconds;
                var spine = !droppedMidSpine && t >= 0.5f;
                if (spine)
                    droppedMidSpine = true;
                actor.LeaveAfterimage(arena.Interior, point, direction, spine);
            }

            actor.TickGhosts(dt);
        }

        bullet.Consumed = true;
        actor.Place(fore);
        actor.LeaveAfterimage(arena.Interior, fore, direction, spine: true);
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
        /// 突进残影。真身复制能成时留下姿态；复制经常是空的，所以每一下都再画一具亮的全身。
        /// 黑底上深红色块会看不见，残影用浅色。
        /// </summary>
        internal void LeaveAfterimage(Control parent, Vector2 fieldPoint, Vector2 direction, bool spine)
        {
            if (spine)
            {
                var body = TryDuplicateBody();
                if (body != null)
                    _ghosts.Add(new Ghost(body));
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
                copy.ZIndex = _visuals.ZIndex;
                copy.Modulate = new Color(1f, 0.72f, 0.76f, 0.82f);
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

                // 整棵关掉之后 Spine 不再画网格，残影会空。动画播放器已经停过，身体留着画。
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
        /// 朝突进方向画一具亮的全身：头、斗篷、躯干、双臂、双腿。黑底上深色块会看不见。
        /// 比 40px 的心大出两倍以上，是人划过去，不是刀光。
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
                Scale = new Vector2(1.45f, 1.45f),
                ZIndex = 1,
                Modulate = new Color(1f, 1f, 1f, 0.9f),
            };

            var cloak = new Color(0.78f, 0.1f, 0.16f);
            var body = new Color(0.96f, 0.28f, 0.32f);
            var limb = new Color(0.9f, 0.34f, 0.38f);
            var hood = new Color(1f, 0.46f, 0.48f);
            var face = new Color(1f, 0.9f, 0.84f);
            Poly(root, new Color(1f, 0.82f, 0.84f, 0.42f), [new Vector2(-86f, 0f), new Vector2(-10f, -42f), new Vector2(18f, -6f), new Vector2(4f, 38f), new Vector2(-70f, 34f)]);
            Poly(root, cloak, [new Vector2(-72f, 2f), new Vector2(-8f, -34f), new Vector2(6f, -8f), new Vector2(-4f, 30f), new Vector2(-58f, 26f)]);
            Poly(root, limb, [new Vector2(-6f, 6f), new Vector2(8f, 2f), new Vector2(-18f, 40f), new Vector2(-34f, 34f)]);
            Poly(root, limb, [new Vector2(8f, 4f), new Vector2(22f, 0f), new Vector2(52f, 28f), new Vector2(36f, 36f)]);
            Poly(root, body, [new Vector2(-4f, -30f), new Vector2(30f, -34f), new Vector2(34f, 12f), new Vector2(0f, 16f)]);
            Poly(root, limb, [new Vector2(2f, -16f), new Vector2(16f, -22f), new Vector2(-8f, 6f), new Vector2(-16f, -2f)]);
            Poly(root, limb, [new Vector2(12f, -18f), new Vector2(24f, -24f), new Vector2(68f, -8f), new Vector2(62f, 4f), new Vector2(20f, -6f)]);
            Poly(root, hood, [new Vector2(16f, -22f), new Vector2(28f, -62f), new Vector2(58f, -48f), new Vector2(52f, -16f), new Vector2(26f, -12f)]);
            Poly(root, face, [new Vector2(30f, -46f), new Vector2(46f, -52f), new Vector2(50f, -34f), new Vector2(34f, -28f)]);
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

                const float hold = 0.7f;
                const float fade = 0.85f;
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
