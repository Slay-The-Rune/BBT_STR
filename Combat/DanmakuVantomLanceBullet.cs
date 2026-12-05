using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace BBT_STR.Combat;

/// <summary>
/// 墨水长枪：实例化 <c>vantom.tscn</c>，只留墨迹 <c>attack</c> 的 <c>whip_v2</c>，
/// 从屏外飞入，尖端顶到战斗框对侧；镰刀 / 闲置尾巴藏掉。
/// </summary>
internal static class DanmakuVantomLanceBullet
{
    internal const string TypeId = "vantom_lance";

    internal const string VisualsScenePath = "res://scenes/creature_visuals/vantom.tscn";

    internal const string VisualChildName = "VantomLanceVisual";

    internal const string AttackAnimName = "attack";

    internal const float GrazePoints = 2f;

    internal const float TelegraphSeconds = 0.26f;

    internal const float ExtendSeconds = 0.48f;

    internal const float HoldSeconds = 0.18f;

    internal const float RetractSeconds = 0.34f;

    internal const float TotalSeconds = TelegraphSeconds + ExtendSeconds + HoldSeconds + RetractSeconds;

    internal const float VisualWidthPx = 200f;

    internal const float HitboxWidthPx = 30f;

    internal const float OffscreenPadPx = 220f;

    internal const float TipOvershootPx = 28f;

    internal const float ExtraRootPx = 80f;

    /// <summary>沿刺入方向拉长，让鞭尖能顶到框对侧。</summary>
    internal const float CloneScaleAlong = 2.05f;

    /// <summary><c>whip_v2</c> 原条很细，垂直方向加粗。</summary>
    internal const float CloneScaleThick = 2.6f;

    private const float OriginPadPx = 8f;

    private static readonly Color WarningTint = new(0.85f, 1f, 0.85f, 0.38f);

    private static readonly Color FallbackSpearTint = new(0.02f, 0.02f, 0.03f, 1f);

    internal static float ComputeSpearHeight(Rect2 bounds) =>
        bounds.Size.Y + TipOvershootPx + OffscreenPadPx + ExtraRootPx;

    internal static DanmakuBullet Create(
        Rect2 bounds, float lockedX, bool fromTop, int damage, Transform2D placement, bool showWarning)
    {
        var height = ComputeSpearHeight(bounds);
        var visualSize = new Vector2(VisualWidthPx, height);
        var halfHit = HitboxWidthPx * 0.5f;
        var x = Mathf.Clamp(
            lockedX,
            bounds.Position.X + halfHit,
            bounds.End.X - halfHit);
        var startY = fromTop
            ? bounds.Position.Y - visualSize.Y - OffscreenPadPx
            : bounds.End.Y + OffscreenPadPx;
        var stabbedY = fromTop
            ? bounds.End.Y + TipOvershootPx - visualSize.Y
            : bounds.Position.Y - TipOvershootPx;
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = new Vector2(x - VisualWidthPx * 0.5f, startY),
            Velocity = Vector2.Zero,
            VisualSize = visualSize,
            HitboxSize = new Vector2(HitboxWidthPx, height * 0.9f),
            TexturePath = string.Empty,
            GrazePoints = GrazePoints,
            Indestructible = true,
            Damage = damage,
            VantomLanceRuntime = new DanmakuVantomLanceRuntime
            {
                FromTop = fromTop,
                LockedX = x,
                StartY = startY,
                StabbedY = stabbedY,
                Playable = bounds,
                Placement = placement,
                ShowWarning = showWarning,
            },
        };
    }

    internal static Control CreateVisual(DanmakuBullet data)
    {
        var node = new Control
        {
            Name = $"Bullet_{data.TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = data.VisualSize,
            Size = data.VisualSize,
            Position = data.Position,
            ClipContents = false,
        };

        if (data.VantomLanceRuntime is { ShowWarning: true })
        {
            node.AddChild(new ColorRect
            {
                Name = "Warning",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Color = WarningTint,
            });
        }

        node.AddChild(new ColorRect
        {
            Name = "FallbackSpear",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = FallbackSpearTint,
            Visible = false,
        });

        TryAttachClone(node, data);
        SyncVisual(node, data);
        return node;
    }

    /// <summary>肢解转框：在任意父节点上挂一条 <c>whip_v2</c>（不走弹列表）。<paramref name="fromTop"/> 为 false 时尖端在控件顶边、向上抽。</summary>
    internal static NCreatureVisuals? AttachStandaloneWhip(
        Control parent, Vector2 visualSize, bool fromTop, bool alignToSpear = true)
    {
        if (!ResourceLoader.Exists(VisualsScenePath))
            return null;

        var scene = GD.Load<PackedScene>(VisualsScenePath);
        var visuals = scene?.Instantiate<NCreatureVisuals>(PackedScene.GenEditState.Disabled);
        if (visuals == null)
            return null;

        visuals.Name = VisualChildName;
        StripCloneExtras(visuals);
        DisableTailDissolve(visuals);
        LayoutClone(visuals, fromTop, visualSize);
        visuals.Ready += () =>
        {
            if (!GodotObject.IsInstanceValid(visuals))
                return;
            DisableTailDissolve(visuals);
            var spine = GetSpineSpriteNode(visuals);
            if (spine == null)
                return;
            EnsurePoseHider(spine, alignToSpear ? parent : null, visuals);
            HideAfterPose(spine, visuals);
        };
        parent.AddChildSafely(visuals);
        return visuals;
    }

    internal static bool TryPlayStandaloneAttack(NCreatureVisuals visuals, float? seconds = null)
    {
        var spine = GetSpineSpriteNode(visuals);
        return spine != null && TryStartAttack(spine, seconds);
    }

    internal static void TickMotion(DanmakuBullet bullet, float delta)
    {
        var rt = bullet.VantomLanceRuntime;
        if (rt == null)
            return;

        rt.Elapsed += delta;
        var height = ComputeSpearHeight(rt.Playable);
        var x = rt.LockedX - VisualWidthPx * 0.5f;
        bullet.VisualSize = new Vector2(VisualWidthPx, height);
        bullet.HitboxSize = new Vector2(HitboxWidthPx, height * 0.9f);
        bullet.Position = new Vector2(x, ComputeY(rt));
    }

    internal static bool TickLifetime(DanmakuBullet bullet, float delta)
    {
        var rt = bullet.VantomLanceRuntime;
        if (rt == null)
            return true;

        _ = delta;
        return rt.Elapsed >= TotalSeconds;
    }

    internal static bool CanDamage(DanmakuBullet bullet)
    {
        var rt = bullet.VantomLanceRuntime;
        if (rt == null || rt.Elapsed < TelegraphSeconds)
            return false;

        var t = rt.Elapsed - TelegraphSeconds;
        if (t < ExtendSeconds * 0.4f)
            return false;
        if (t > ExtendSeconds + HoldSeconds + RetractSeconds * 0.45f)
            return false;

        return OverlapPlayableY(bullet, rt.Playable) >= 28f;
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        node.Size = data.VisualSize;
        node.CustomMinimumSize = data.VisualSize;
        node.Position = data.Position;

        var rt = data.VantomLanceRuntime;
        if (rt != null)
        {
            node.Rotation = rt.Placement.Rotation;
            node.Position = rt.Placement * data.Position;
        }

        var telegraph = rt != null && rt.Elapsed < TelegraphSeconds;
        var showSpear = !telegraph && rt != null;

        var visuals = node.GetNodeOrNull<NCreatureVisuals>(VisualChildName);
        var hasClone = visuals != null && GodotObject.IsInstanceValid(visuals);
        if (hasClone && rt != null)
        {
            visuals!.Visible = true;
            visuals.Modulate = new Color(1f, 1f, 1f, showSpear ? 1f : 0f);
            LayoutClone(visuals, rt.FromTop, data.VisualSize);
            var spine = GetSpineSpriteNode(visuals);
            if (spine != null)
            {
                EnsurePoseHider(spine, node, visuals);
                HideAfterPose(spine, visuals);
                if (showSpear && !rt.AnimStarted)
                    rt.AnimStarted = TryStartAttack(spine);
            }

            AlignCloneToWarning(node, visuals, spine);
        }

        if (node.GetNodeOrNull<ColorRect>("FallbackSpear") is { } fallback)
        {
            fallback.Visible = showSpear && !hasClone;
            if (fallback.Visible && rt != null)
            {
                fallback.Size = new Vector2(HitboxWidthPx, data.VisualSize.Y);
                fallback.Position = new Vector2((data.VisualSize.X - HitboxWidthPx) * 0.5f, 0f);
            }
        }

        if (node.GetNodeOrNull<ColorRect>("Warning") is { } warn)
        {
            warn.Visible = telegraph;
            if (rt == null)
                return;

            var playableTop = rt.Playable.Position.Y - data.Position.Y;
            warn.Size = new Vector2(6f, rt.Playable.Size.Y);
            warn.Position = new Vector2((data.VisualSize.X - 6f) * 0.5f, playableTop);
        }
    }

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        var visualCenter = bullet.Position + bullet.VisualSize * 0.5f;
        var hitbox = new Rect2(visualCenter - bullet.HitboxSize * 0.5f, bullet.HitboxSize);
        return bullet.VantomLanceRuntime is { } rt ? rt.Placement * hitbox : hitbox;
    }

    private static void TryAttachClone(Control node, DanmakuBullet data)
    {
        if (!ResourceLoader.Exists(VisualsScenePath))
            return;

        var scene = GD.Load<PackedScene>(VisualsScenePath);
        var visuals = scene?.Instantiate<NCreatureVisuals>(PackedScene.GenEditState.Disabled);
        if (visuals == null)
            return;

        visuals.Name = VisualChildName;
        StripCloneExtras(visuals);
        DisableTailDissolve(visuals);
        LayoutClone(visuals, data.VantomLanceRuntime?.FromTop ?? true, data.VisualSize);
        visuals.Ready += () =>
        {
            if (!GodotObject.IsInstanceValid(visuals))
                return;
            DisableTailDissolve(visuals);
            var spine = GetSpineSpriteNode(visuals);
            if (spine == null)
                return;
            var parent = visuals.GetParent() as Control;
            EnsurePoseHider(spine, parent, visuals);
            HideAfterPose(spine, visuals);
            if (parent != null)
                AlignCloneToWarning(parent, visuals, spine);
        };
        node.AddChildSafely(visuals);
    }

    private static void LayoutClone(NCreatureVisuals visuals, bool fromTop, Vector2 visualSize)
    {
        // 局部 +X 拉长触手，+Y 加粗细鞭。旋转后 +X 沿刺入方向。
        visuals.Scale = new Vector2(CloneScaleAlong, CloneScaleThick);
        visuals.Rotation = fromTop ? -Mathf.Pi * 0.5f : Mathf.Pi * 0.5f;
        visuals.Position = fromTop
            ? new Vector2(visualSize.X * 0.5f, OriginPadPx)
            : new Vector2(visualSize.X * 0.5f, visualSize.Y - OriginPadPx);
    }

    private static void AlignCloneToWarning(Control spearRoot, NCreatureVisuals visuals, Node? spine)
    {
        if (!GodotObject.IsInstanceValid(spearRoot)
            || !GodotObject.IsInstanceValid(visuals)
            || !spearRoot.IsInsideTree()
            || !visuals.IsInsideTree())
            return;

        var tentacleCanvas = TryGetWhipCanvasPosition(spine) ?? TryGetTailSlotCanvas(visuals);
        if (tentacleCanvas == null)
            return;

        var parentXform = spearRoot.GetGlobalTransformWithCanvas();
        if (Mathf.IsZeroApprox(parentXform.Determinant()))
            return;

        var localTentacle = parentXform.AffineInverse() * tentacleCanvas.Value;
        var dx = spearRoot.Size.X * 0.5f - localTentacle.X;
        if (Mathf.Abs(dx) < 0.25f)
            return;

        visuals.Position += new Vector2(dx, 0f);
    }

    private static Vector2? TryGetWhipCanvasPosition(Node? spine)
    {
        if (spine is not Node2D sprite || !GodotObject.IsInstanceValid(sprite) || !sprite.IsInsideTree())
            return null;

        try
        {
            var bone = GetCachedWhipBone(spine);
            if (bone == null || !bone.HasMethod("get_world_x") || !bone.HasMethod("get_world_y"))
                return null;

            var local = new Vector2(
                bone.Call("get_world_x").AsSingle(),
                bone.Call("get_world_y").AsSingle());
            return sprite.GetGlobalTransformWithCanvas() * local;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static Vector2? TryGetTailSlotCanvas(NCreatureVisuals visuals)
    {
        var item = visuals.GetNodeOrNull<CanvasItem>("%TailSlotNode");
        if (item == null || !GodotObject.IsInstanceValid(item) || !item.IsInsideTree())
            return null;
        return item.GetGlobalTransformWithCanvas().Origin;
    }

    private static void StripCloneExtras(Node root)
    {
        var toFree = new List<Node>();
        CollectStripTargets(root, toFree);
        foreach (var node in toFree)
        {
            if (GodotObject.IsInstanceValid(node))
                node.Free();
        }

        var bounds = root.GetNodeOrNull<CanvasItem>("%Bounds");
        if (bounds != null)
            bounds.Visible = false;

        foreach (var name in new[] { "MegabladeSlotNode", "TailBladeSlotNode", "MegatailSlotNode" })
        {
            if (root.FindChild(name, recursive: true, owned: false) is CanvasItem blade)
                blade.Visible = false;
        }
    }

    private static void CollectStripTargets(Node node, List<Node> toFree)
    {
        if (node.Name == "NVantomVfx" || node is GpuParticles2D)
        {
            toFree.Add(node);
            return;
        }

        foreach (var child in node.GetChildren())
            CollectStripTargets(child, toFree);
    }

    private static void DisableTailDissolve(Node visuals)
    {
        foreach (var name in new[] { "TailSlotNode", "TailBladeSlotNode", "MegabladeSlotNode" })
        {
            var slotNode = visuals.FindChild(name, recursive: true, owned: false);
            if (slotNode == null || !GodotObject.IsInstanceValid(slotNode))
                continue;

            try
            {
                if (slotNode.HasMethod("set_normal_material"))
                    slotNode.Call("set_normal_material", default(Variant));
                slotNode.Set("normal_material", default(Variant));
            }
            catch (Exception)
            {
                // SpineSlotNode 材质接口因版本而异时忽略。
            }

            if (slotNode is CanvasItem item)
                item.Material = null;
        }
    }

    /// <summary>
    /// 连 SpineSprite 的 pose 信号藏镰刀。不要在模组里再派生 Node——会撞 Harmony JIT。
    /// </summary>
    private static void EnsurePoseHider(Node spine, Control? spearRoot, NCreatureVisuals visuals)
    {
        const string metaKey = "bbt_str_lance_hide_hooked";
        if (!GodotObject.IsInstanceValid(spine) || spine.HasMeta(metaKey))
            return;

        spine.SetMeta(metaKey, true);
        if (!spine.HasSignal("world_transforms_changed"))
            return;

        void AfterPose()
        {
            if (!GodotObject.IsInstanceValid(spine))
                return;
            HideAfterPose(spine, visuals);
            if (spearRoot != null && GodotObject.IsInstanceValid(spearRoot))
                AlignCloneToWarning(spearRoot, visuals, spine);
        }

        try
        {
            // 该信号带 1 个 spine 参数；0 参 Callable 会每帧刷 Invalid argument count。
            spine.Connect("world_transforms_changed", Callable.From<GodotObject>(_ => AfterPose()));
        }
        catch (Exception)
        {
            // 信号对不上时仍靠 SyncVisual 藏一次。
        }
    }

    private static void HideAfterPose(Node spine, NCreatureVisuals? visuals)
    {
        HideNonTentacleSlots(spine);
        HideBladeBones(spine);
        if (visuals != null)
        {
            foreach (var name in new[] { "MegabladeSlotNode", "TailBladeSlotNode", "MegatailSlotNode" })
            {
                if (visuals.FindChild(name, recursive: true, owned: false) is CanvasItem blade)
                    blade.Visible = false;
            }
        }
    }

    private static bool TryStartAttack(Node spine, float? seconds = null)
    {
        try
        {
            if (!GodotObject.IsInstanceValid(spine) || !spine.HasMethod("get_animation_state"))
                return false;

            var state = spine.Call("get_animation_state").AsGodotObject();
            if (state == null)
                return false;

            var entry = state.Callv("set_animation", [AttackAnimName, false, 0]).AsGodotObject();
            if (entry == null)
                return false;

            StretchAttackToWindow(entry, seconds ?? ExtendSeconds + HoldSeconds + RetractSeconds);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static void StretchAttackToWindow(GodotObject? entry, float window)
    {
        if (entry == null || !GodotObject.IsInstanceValid(entry) || !entry.HasMethod("get_animation"))
            return;

        try
        {
            var anim = entry.Call("get_animation").AsGodotObject();
            var duration = anim != null && anim.HasMethod("get_duration")
                ? anim.Call("get_duration").AsSingle()
                : 0f;
            if (entry.HasMethod("set_mix_duration"))
                entry.Call("set_mix_duration", 0f);
            if (entry.HasMethod("set_loop"))
                entry.Call("set_loop", false);
            if (duration > 0.05f && window > 0.05f && entry.HasMethod("set_time_scale"))
                entry.Call("set_time_scale", duration / window);
        }
        catch (Exception)
        {
            // 拉长时间轴失败时仍播原速 attack。
        }
    }

    private static void HideNonTentacleSlots(Node spine)
    {
        try
        {
            var skeleton = GetCachedSkeleton(spine);
            if (skeleton == null)
                return;

            foreach (var name in ForcedHiddenSlotNames)
            {
                try
                {
                    if (skeleton.HasMethod("set_attachment"))
                        skeleton.Call("set_attachment", name, "");
                }
                catch (Exception)
                {
                    // 个别槽名不存在时继续。
                }
            }

            var slots = GetCachedSlots(spine, skeleton);
            if (slots == null)
                return;

            foreach (var item in slots)
            {
                var slot = item.AsGodotObject();
                if (slot == null)
                    continue;
                if (ShouldKeepTentacleSlot(ReadSlotName(slot)))
                {
                    RestoreSlot(slot);
                    continue;
                }

                ClearSlot(slot);
            }
        }
        catch (Exception)
        {
            // 槽接口对不上时不让弹幕更新炸掉。
        }
    }

    private static void HideBladeBones(Node spine)
    {
        try
        {
            foreach (var item in GetCachedHideBones(spine))
            {
                var bone = item.AsGodotObject();
                if (bone == null || !GodotObject.IsInstanceValid(bone))
                    continue;
                if (bone.HasMethod("set_scale_x"))
                    bone.Call("set_scale_x", 0f);
                if (bone.HasMethod("set_scale_y"))
                    bone.Call("set_scale_y", 0f);
            }
        }
        catch (Exception)
        {
            // 骨骼缩放失败时仍靠清槽隐藏。
        }
    }

    private const string CachedSkelMeta = "bbt_str_lance_skel";

    private const string CachedSlotsMeta = "bbt_str_lance_slots";

    private const string CachedBonesMeta = "bbt_str_lance_hide_bones";

    private const string CachedWhipMeta = "bbt_str_lance_whip_bone";

    /// <summary>
    /// Spine 包装对象会连 <c>_internal_spine_objects_invalidated</c>；每帧 get_skeleton/get_slots/find_bone 会重复 Connect。
    /// </summary>
    private static GodotObject? GetCachedSkeleton(Node spine)
    {
        if (!GodotObject.IsInstanceValid(spine))
            return null;

        if (spine.HasMeta(CachedSkelMeta))
        {
            var cached = spine.GetMeta(CachedSkelMeta).AsGodotObject();
            if (cached != null && GodotObject.IsInstanceValid(cached))
                return cached;
        }

        if (!spine.HasMethod("get_skeleton"))
            return null;

        var skeleton = spine.Call("get_skeleton").AsGodotObject();
        if (skeleton != null)
            spine.SetMeta(CachedSkelMeta, skeleton);
        return skeleton;
    }

    private static Godot.Collections.Array? GetCachedSlots(Node spine, GodotObject skeleton)
    {
        if (spine.HasMeta(CachedSlotsMeta))
            return spine.GetMeta(CachedSlotsMeta).AsGodotArray();

        if (!skeleton.HasMethod("get_slots"))
            return null;

        var slots = skeleton.Call("get_slots").AsGodotArray();
        spine.SetMeta(CachedSlotsMeta, slots);
        return slots;
    }

    private static Godot.Collections.Array GetCachedHideBones(Node spine)
    {
        if (spine.HasMeta(CachedBonesMeta))
            return spine.GetMeta(CachedBonesMeta).AsGodotArray();

        var bones = new Godot.Collections.Array();
        var skeleton = GetCachedSkeleton(spine);
        if (skeleton != null && skeleton.HasMethod("find_bone"))
        {
            foreach (var name in HiddenBoneNames)
            {
                var bone = skeleton.Call("find_bone", name).AsGodotObject();
                if (bone != null)
                    bones.Add(bone);
            }
        }

        spine.SetMeta(CachedBonesMeta, bones);
        return bones;
    }

    private static GodotObject? GetCachedWhipBone(Node spine)
    {
        if (spine.HasMeta(CachedWhipMeta))
        {
            var cached = spine.GetMeta(CachedWhipMeta).AsGodotObject();
            if (cached != null && GodotObject.IsInstanceValid(cached))
                return cached;
        }

        var skeleton = GetCachedSkeleton(spine);
        if (skeleton == null || !skeleton.HasMethod("find_bone"))
            return null;

        foreach (var name in new[] { "whip_base", "whip_ctrl_7", "whip_ctrl0" })
        {
            var bone = skeleton.Call("find_bone", name).AsGodotObject();
            if (bone == null)
                continue;
            spine.SetMeta(CachedWhipMeta, bone);
            return bone;
        }

        return null;
    }

    private static string ReadSlotName(GodotObject slot)
    {
        try
        {
            if (!slot.HasMethod("get_data"))
                return string.Empty;

            var data = slot.Call("get_data").AsGodotObject();
            if (data == null)
                return string.Empty;

            if (data.HasMethod("get_slot_name"))
                return data.Call("get_slot_name").AsString();
            if (data.HasMethod("get_name"))
                return data.Call("get_name").AsString();
        }
        catch (Exception)
        {
            return string.Empty;
        }

        return string.Empty;
    }

    private static bool ShouldKeepTentacleSlot(string name)
    {
        if (string.IsNullOrEmpty(name))
            return false;

        var n = name.ToLowerInvariant();
        if (n.Contains("mega") || n.Contains("blade") || n.Contains("shine") || n.Contains("hook"))
            return false;

        return n.Contains("whip");
    }

    private static void RestoreSlot(GodotObject slot)
    {
        if (slot.HasMethod("set_color"))
            slot.Call("set_color", Colors.White);
    }

    private static void ClearSlot(GodotObject slot)
    {
        if (slot.HasMethod("set_attachment"))
            slot.Call("set_attachment", default(Variant));
        if (slot.HasMethod("set_color"))
            slot.Call("set_color", Colors.Transparent);
    }

    private static Node? GetSpineSpriteNode(NCreatureVisuals visuals)
    {
        var body = visuals.GetNodeOrNull<Node>("%Visuals");
        if (body != null && body.GetClass() == "SpineSprite")
            return body;
        return null;
    }

    private static float ComputeY(DanmakuVantomLanceRuntime rt)
    {
        var t = rt.Elapsed;
        if (t < TelegraphSeconds)
            return rt.StartY;

        t -= TelegraphSeconds;
        if (t < ExtendSeconds)
        {
            var u = t / ExtendSeconds;
            var eased = 1f - Mathf.Pow(1f - u, 3f);
            return Mathf.Lerp(rt.StartY, rt.StabbedY, eased);
        }

        t -= ExtendSeconds;
        if (t < HoldSeconds)
            return rt.StabbedY;

        t -= HoldSeconds;
        var r = Mathf.Clamp(t / RetractSeconds, 0f, 1f);
        return Mathf.Lerp(rt.StabbedY, rt.StartY, r * r);
    }

    private static float OverlapPlayableY(DanmakuBullet bullet, Rect2 playable)
    {
        var vis = new Rect2(bullet.Position, bullet.VisualSize);
        var top = Mathf.Max(vis.Position.Y, playable.Position.Y);
        var bottom = Mathf.Min(vis.End.Y, playable.End.Y);
        return Mathf.Max(0f, bottom - top);
    }

    private static readonly string[] ForcedHiddenSlotNames =
    [
        "megablade", "megashine", "megatail", "main_blade",
        "tail", "tail_hook", "tail_clip",
        "tail_eye_1", "tail_eye_2", "tail_eye_3", "tail_eye_4", "tail_eye_5",
        "tail_eye_6", "tail_eye_7", "tail_eye_8", "tail_eye_9", "tail_eye_10",
    ];

    private static readonly string[] HiddenBoneNames =
    [
        "megablade", "megatail", "megatail_base", "main_megablade", "track_megablade",
        "main_blade", "track_blade", "megablade_rot_const", "megatail_rot_const",
    ];
}

internal sealed class DanmakuVantomLanceRuntime
{
    internal bool FromTop { get; init; }

    internal bool ShowWarning { get; init; }

    internal float LockedX { get; init; }

    internal float StartY { get; init; }

    internal float StabbedY { get; init; }

    internal Rect2 Playable { get; init; }

    internal Transform2D Placement { get; init; } = Transform2D.Identity;

    internal float Elapsed { get; set; }

    internal bool AnimStarted { get; set; }
}
