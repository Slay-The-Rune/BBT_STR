using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace BBT_STR.Combat;

/// <summary>
/// 红宝石劫掠者弹。挥舞用 <c>spr_ruby_axe_handled</c>：<c>obj_axebullet</c> 的向左初速、向右重力和每 3 帧 45°。
/// 贴图按原像素放大 4 倍画出（Susie Create 是 2 倍，那一档在这框里比心还小）。判定跟放大走。
/// 大力挥舞用 <c>spr_whiteax2</c> 两帧。拳头用 <c>spr_ruby_fist</c>（底已是透明，黑边是拳的描边），比斧再大一档，穿过框更慢。
/// 弩箭用原版 <c>arrow</c>（<c>ruby_raider_bolt.png</c>），穿过瞄准点钉进对面的框，尖从框外露出一点。
/// 命中不消失，可消可擦，跨回合留下。
/// </summary>
internal static class DanmakuRubyRaiderBullets
{
    internal const string SwingAxeTypeId = "ruby_raider_swing_axe";

    internal const string HeavyAxeTypeId = "ruby_raider_heavy_axe";

    internal const string FistTypeId = "ruby_raider_fist";

    internal const string BoltTypeId = "ruby_raider_bolt";

    internal const string DashTypeId = "ruby_raider_dash";

    /// <summary>Deltarune 房间速度。位移按帧值乘这个数，再乘框高比例，得到像素/秒。</summary>
    internal const float SwingLogicFps = 30f;

    /// <summary>
    /// 原像素 4 倍，落在 3～4 倍里，用来换掉 Susie Create 的 2 倍观感。
    /// 必须配 <see cref="TextureRect.StretchModeEnum.Scale"/>，否则贴图仍按 32×30 画在控件左上角。
    /// </summary>
    internal const float SpriteScale = 4f;

    internal const float BoltSpeed = 1150f;

    /// <summary>
    /// 图集附件 48×38，尖在左下、尾在右上。按 1.6 倍最近邻画出（77×61，斜向箭身大约 96px）。
    /// 斧仍用 <see cref="SpriteScale"/>，拳用 <see cref="FistSpriteScale"/>。
    /// </summary>
    private const float BoltSpriteScale = 1.6f;

    /// <summary>尖穿出框外缘的长度（沿箭身）。</summary>
    private const float BoltPierceOut = 11f;

    /// <summary>斜着钉进框时，框内那段最多按框厚的这么多倍算，免得贴边擦过时尖伸得太远。</summary>
    private const float BoltWallSpanCap = 3f;

    private const float BoltNativeWidth = 48f;

    private const float BoltNativeHeight = 38f;

    /// <summary>
    /// 尖像素在左下 (0,37)，箭尾在右上 (47,0)。相对贴图中心 (24,19) 的本地偏移，未缩放。
    /// </summary>
    private static readonly Vector2 BoltTipLocal = new(-24f, 18f);

    /// <summary>插框时让尖落到钉点，箭身留在来路上。</summary>
    private static float BoltTipLead => BoltTipLocal.Length() * BoltSpriteScale;

    /// <summary>
    /// 箭身沿尖的方向，源图像素。从左下尖到右上尾约 60px，杆身连描边约 14px 厚（箭头更宽，不算进去）。
    /// </summary>
    private static readonly Vector2 BoltShaftSize = new(58f, 14f);

    /// <summary>
    /// 拳比斧的 4 倍再大一档。30×22 乘 4.75 大约 142×104，判定跟贴图一起长。
    /// </summary>
    private const float FistSpriteScale = 4.75f;

    private static readonly Color Skin = new("f0c2a0");

    private static readonly Color SkinShade = new("c4846a");

    internal static bool IsRuby(string typeId) =>
        typeId is SwingAxeTypeId or HeavyAxeTypeId or FistTypeId or BoltTypeId or DashTypeId;

    internal static bool PersistsOnSoulHit(DanmakuBullet bullet) => bullet.TypeId == BoltTypeId;

    internal static void OnSoulHit(DanmakuBullet bullet, ulong playerNetId)
    {
        if (bullet.TypeId != FistTypeId || bullet.RubyRaiderRuntime is not { } runtime)
            return;

        DanmakuRubyRaiderSoulStun.Apply(playerNetId, runtime.Direction, runtime.Center);
    }

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        if (TryGetOrientedHitbox(bullet, out var orientedCenter, out var orientedSize, out var orientedRotation))
            return DanmakuRotatedHitbox.GetEnclosingAabb(orientedCenter, orientedSize, orientedRotation);

        var center = bullet.RubyRaiderRuntime?.Center ?? bullet.Position + bullet.VisualSize * 0.5f;
        return DanmakuRotatedHitbox.GetEnclosingAabb(center, bullet.HitboxSize, bullet.RotationRadians);
    }

    /// <summary>
    /// 大斧和突进按贴图朝向做定向矩形。外接 AABB 会在转到斜向时胀成方块，判定和调试框都会跟着乱跳。
    /// </summary>
    internal static bool TryGetOrientedHitbox(
        DanmakuBullet bullet,
        out Vector2 center,
        out Vector2 size,
        out float rotation)
    {
        center = default;
        size = default;
        rotation = 0f;
        if (bullet.TypeId is not (HeavyAxeTypeId or DashTypeId or BoltTypeId))
            return false;

        if (bullet.RubyRaiderRuntime is not { } runtime)
            return false;

        center = runtime.Center;
        if (bullet.TypeId == BoltTypeId)
        {
            size = BoltShaftSize * BoltSpriteScale;
            rotation = bullet.RotationRadians + BoltTipLocal.Angle();
            return true;
        }

        size = bullet.HitboxSize;
        rotation = bullet.RotationRadians;
        return size.X > 0f && size.Y > 0f;
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        if (!GodotObject.IsInstanceValid(node))
            return;

        var pivot = data.RubyRaiderRuntime?.Pivot ?? data.VisualSize * 0.5f;
        node.Position = data.Position;
        node.PivotOffset = pivot;
        node.Rotation = data.RotationRadians;
        node.Size = data.VisualSize;
        if (node.GetNodeOrNull<TextureRect>("Sprite") is { } sprite)
        {
            sprite.StretchMode = TextureRect.StretchModeEnum.Scale;
            sprite.Size = data.VisualSize;
        }

        if (data.TypeId == BoltTypeId && data.RubyRaiderRuntime is { Stuck: true, Pierce: { } pierce } runtime)
            SyncPierce(node, data, runtime, pierce);

        if (data.TypeId == FistTypeId && data.RubyRaiderRuntime is { } fist)
        {
            node.Scale = fist.Squash;
            node.Modulate = Colors.White with { A = fist.FistAlpha };
            if (fist.ImpactFxPending)
            {
                fist.ImpactFxPending = false;
                if (node.GetParent() is CanvasItem layer)
                    SpawnFistImpact(layer, fist);
            }
        }
    }

    /// <summary>
    /// 撞框特效画在弹场层上，留在撞点不跟拳走：框沿白闪、贴着框边压扁的冲击环、
    /// 往拳头来向和两侧崩开的火花和框色碎屑。全部用补间收尾，自己释放。
    /// </summary>
    private static void SpawnFistImpact(CanvasItem layer, DanmakuRubyRaiderRuntime runtime)
    {
        var n = -runtime.Direction;
        // 让局部 +Y 正好落在 n 上：Godot 里 +X 转到 t 后，+Y 是 t 顺时针转 90°。
        var t = new Vector2(n.Y, -n.X);
        var root = new Node2D
        {
            Name = "FistImpact",
            Position = runtime.ImpactPoint,
            Rotation = t.Angle(),
        };
        layer.AddChildSafely(root);

        // 局部坐标：+X 沿框边，+Y 朝框外（拳头来的方向）。
        var thickness = Mathf.Max(4f, runtime.FrameThickness);
        var halfSpan = 30f * FistSpriteScale * 0.5f * 0.95f;
        var flash = new Polygon2D
        {
            Name = "Flash",
            Color = Colors.White,
            Polygon =
            [
                new Vector2(-halfSpan, -2f),
                new Vector2(halfSpan, -2f),
                new Vector2(halfSpan * 0.8f, thickness + 2f),
                new Vector2(-halfSpan * 0.8f, thickness + 2f),
            ],
        };
        root.AddChild(flash);

        var ring = new Line2D
        {
            Name = "Ring",
            Width = 6f,
            DefaultColor = new Color(1f, 0.96f, 0.85f),
            Closed = true,
            Scale = new Vector2(0.35f, 0.35f),
        };
        const int ringPoints = 24;
        var ringShape = new Vector2[ringPoints];
        for (var i = 0; i < ringPoints; i++)
        {
            var a = Mathf.Tau * i / ringPoints;
            ringShape[i] = new Vector2(Mathf.Cos(a) * 120f, Mathf.Sin(a) * 34f);
        }

        ring.Points = ringShape;
        root.AddChild(ring);

        var tween = root.CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(flash, "modulate:a", 0f, 0.16f).SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Quad);
        tween.TweenProperty(ring, "scale", new Vector2(1.25f, 1.25f), 0.24f).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Expo);
        tween.TweenProperty(ring, "width", 1f, 0.24f).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
        tween.TweenProperty(ring, "modulate:a", 0f, 0.24f).SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Quad);

        for (var i = 0; i < 9; i++)
        {
            var side = i % 2 == 0 ? 1f : -1f;
            var spread = (float)(FxRng.NextDouble() * 1.05 + 0.12);
            var heading = new Vector2(Mathf.Cos(spread) * side, Mathf.Sin(spread));
            var length = 14f + (float)FxRng.NextDouble() * 18f;
            var start = new Vector2(((float)FxRng.NextDouble() - 0.5f) * halfSpan * 1.4f, thickness * 0.5f);
            var spark = new Line2D
            {
                Points = [Vector2.Zero, heading * length],
                Width = 3f + (float)FxRng.NextDouble() * 2f,
                DefaultColor = new Color(1f, 0.93f, 0.7f),
                Position = start,
                BeginCapMode = Line2D.LineCapMode.Round,
            };
            root.AddChild(spark);
            var travel = 40f + (float)FxRng.NextDouble() * 55f;
            var life = 0.16f + (float)FxRng.NextDouble() * 0.1f;
            tween.TweenProperty(spark, "position", start + heading * travel, life).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
            tween.TweenProperty(spark, "modulate:a", 0f, life).SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Quad);
        }

        for (var i = 0; i < 7; i++)
        {
            var side = i % 2 == 0 ? 1f : -1f;
            var spread = (float)(FxRng.NextDouble() * 1.2 + 0.2);
            var heading = new Vector2(Mathf.Cos(spread) * side, Mathf.Sin(spread));
            var size = 4f + (float)FxRng.NextDouble() * 4f;
            var start = new Vector2(((float)FxRng.NextDouble() - 0.5f) * halfSpan, thickness * 0.5f);
            var chip = new Polygon2D
            {
                Color = runtime.FrameColor,
                Polygon =
                [
                    new Vector2(-size, -size * 0.6f),
                    new Vector2(size * 0.8f, -size),
                    new Vector2(size, size * 0.7f),
                    new Vector2(-size * 0.7f, size),
                ],
                Position = start,
                Rotation = (float)FxRng.NextDouble() * Mathf.Tau,
            };
            root.AddChild(chip);
            var travel = 30f + (float)FxRng.NextDouble() * 45f;
            var life = 0.24f + (float)FxRng.NextDouble() * 0.12f;
            // 碎屑比火花慢、留得久，末尾再往框外飘一点。
            var land = start + heading * travel + new Vector2(0f, 10f);
            tween.TweenProperty(chip, "position", land, life).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
            tween.TweenProperty(chip, "rotation", chip.Rotation + side * 4f, life);
            tween.TweenProperty(chip, "modulate:a", 0f, life).SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Cubic);
        }

        tween.Chain().TweenCallback(Callable.From(root.QueueFree));
    }

    /// <summary>
    /// 穿孔挂在箭节点下，画在箭上面。它自己反转箭的旋转，所以补框和裂纹始终贴着框边走。
    /// </summary>
    private static void SyncPierce(Control node, DanmakuBullet data, DanmakuRubyRaiderRuntime runtime, DanmakuBoltPierce pierce)
    {
        var mark = node.GetNodeOrNull<Node2D>("Pierce");
        if (mark == null)
        {
            mark = BuildPierce(pierce);
            node.AddChildSafely(mark);
        }

        mark.Position = runtime.Pivot + (pierce.WallPoint - runtime.Center).Rotated(-data.RotationRadians);
        mark.Rotation = -data.RotationRadians;
    }

    private static readonly Color CrackInk = new(0.04f, 0.06f, 0.04f);

    /// <summary>
    /// 原点在可玩区边上的入孔处，<c>Normal</c> 朝框外。框厚那一段用框色盖住箭身，看上去箭是从框里穿出去的；
    /// 孔口两侧描一道暗边，再沿框往两边裂开。
    /// </summary>
    private static Node2D BuildPierce(DanmakuBoltPierce pierce)
    {
        var root = new Node2D { Name = "Pierce" };
        var n = pierce.Normal;
        var t = new Vector2(-n.Y, n.X);
        var dir = pierce.Direction;
        var thickness = pierce.Thickness;
        var cross = Mathf.Max(Mathf.Abs(dir.Dot(n)), 1f / BoltWallSpanCap);
        var slant = thickness * dir.Dot(t) / cross;
        var half = BoltShaftSize.Y * BoltSpriteScale * 0.5f / cross + 2f;

        var innerA = t * -half;
        var innerB = t * half;
        var outerA = n * thickness + t * (slant - half);
        var outerB = n * thickness + t * (slant + half);
        root.AddChild(new Polygon2D
        {
            Name = "FramePatch",
            Color = pierce.FrameColor,
            Polygon = [innerA, innerB, outerB, outerA],
        });
        AddCrackLine(root, [innerA, innerB], 2f);
        AddCrackLine(root, [outerA, outerB], 2f);

        var rng = new Random(pierce.Seed);
        var count = 5 + rng.Next(3);
        for (var i = 0; i < count; i++)
        {
            var side = i % 2 == 0 ? 1f : -1f;
            var depth = 0.15f + rng.NextSingle() * 0.7f;
            var along = slant * depth + side * half;
            var point = n * (thickness * depth) + t * along;
            var points = new List<Vector2> { point };
            var heading = t * side + n * ((rng.NextSingle() - 0.5f) * 0.9f);
            var segments = 2 + rng.Next(3);
            for (var s = 0; s < segments; s++)
            {
                var turn = (rng.NextSingle() - 0.5f) * 1.1f;
                heading = heading.Rotated(turn).Normalized();
                point += heading * (4f + rng.NextSingle() * 6f);
                var acrossWall = Mathf.Clamp(point.Dot(n), -2f, thickness + 3f);
                point = n * acrossWall + t * point.Dot(t);
                points.Add(point);
            }

            AddCrackLine(root, [.. points], 1.6f - i * 0.1f);
            if (rng.Next(2) == 0 && points.Count > 2)
            {
                var fork = points[1];
                var forkTo = fork + heading.Rotated(side * (0.6f + rng.NextSingle() * 0.5f)) * (3f + rng.NextSingle() * 4f);
                AddCrackLine(root, [fork, forkTo], 1.1f);
            }
        }

        return root;
    }

    private static void AddCrackLine(Node2D parent, Vector2[] points, float width) =>
        parent.AddChild(new Line2D
        {
            Points = points,
            Width = Mathf.Max(0.8f, width),
            DefaultColor = CrackInk,
            JointMode = Line2D.LineJointMode.Sharp,
            BeginCapMode = Line2D.LineCapMode.None,
            EndCapMode = Line2D.LineCapMode.None,
        });

    internal static Control CreateVisual(DanmakuBullet data)
    {
        if (data.TypeId == DashTypeId)
        {
            return new Control
            {
                Name = "RubyDashHitbox",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Visible = false,
            };
        }

        var node = new Control
        {
            Name = $"Bullet_{data.TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = data.VisualSize,
            CustomMinimumSize = data.VisualSize,
            PivotOffset = data.RubyRaiderRuntime?.Pivot ?? data.VisualSize * 0.5f,
            Position = data.Position,
            Rotation = data.RotationRadians,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };

        if (!string.IsNullOrEmpty(data.TexturePath) && ResourceLoader.Exists(data.TexturePath))
        {
            node.AddChildSafely(new TextureRect
            {
                Name = "Sprite",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = GD.Load<Texture2D>(data.TexturePath),
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                Size = data.VisualSize,
                CustomMinimumSize = data.VisualSize,
            });
        }
        else if (data.TypeId == FistTypeId)
            AddFistArt(node);

        return node;
    }

    /// <summary>
    /// <c>obj_axebullet</c> Create：<c>hspeed = -7.6 - random(1.5)</c>，<c>vspeed = -2 + random(4)</c>，
    /// <c>gravity = 0.13</c>，<c>gravity_direction = 0</c>（加速度朝 +X）。
    /// 比例与骑士齿弹相同：像素/帧 × <see cref="SwingLogicFps"/> × <paramref name="spatialScale"/>。
    /// </summary>
    /// <param name="throwFrom">斧手位置。给了就先从这里甩到 <paramref name="center"/>，再接原弧线。</param>
    internal static DanmakuBullet CreateSwingAxe(
        Vector2 center,
        float spatialScale,
        float destroyX,
        int damage,
        Vector2? throwFrom = null)
    {
        var visual = new Vector2(32f, 30f) * SpriteScale;
        // 不透明区域约 31×23，判定贴着斧刃，不把四周空像素算进去，也不缩成看不见的一小块。
        var bullet = Create(
            SwingAxeTypeId,
            visual,
            new Vector2(31f, 23f) * SpriteScale,
            damage,
            graze: 2f,
            indestructible: false,
            DanmakuBulletAssets.RubyRaiderHandledAxe);
        var scale = spatialScale;
        var time = DanmakuRubyRaiderPace.SwingTimeScale;
        var hDr = -7.6f - Random.Shared.NextSingle() * 1.5f;
        var vDr = -2f + Random.Shared.NextSingle() * 4f;
        var runtime = bullet.RubyRaiderRuntime!;
        // 速度 ×k、重力 ×k²：弧线形状不动，整段飞行按 1/k 变短。
        runtime.Velocity = new Vector2(hDr, vDr) * SwingLogicFps * scale * time;
        runtime.Gravity = 0.13f * SwingLogicFps * SwingLogicFps * scale * time * time;
        runtime.DestroyX = destroyX;
        if (throwFrom is { } from && from.DistanceTo(center) > 24f)
        {
            runtime.ThrowFrom = from;
            runtime.ThrowTo = center;
            runtime.ThrowSeconds = Mathf.Clamp(from.DistanceTo(center) / SwingThrowPxPerSec, SwingThrowMinSeconds, SwingThrowMaxSeconds);
            SetPose(bullet, from, 0f);
            return bullet;
        }

        SetPose(bullet, center, 0f);
        return bullet;
    }

    /// <summary>从斧手甩到弧线起点的平均速度。按距离定时长，再夹在上下限里。</summary>
    private const float SwingThrowPxPerSec = 1500f;

    private const float SwingThrowMinSeconds = 0.14f;

    private const float SwingThrowMaxSeconds = 0.32f;

    /// <summary>甩出时往上抛的比例，按直线距离算。</summary>
    private const float SwingThrowLoft = 0.45f;

    /// <param name="fromLeft">左边斧用 <c>spr_whiteax2</c> 第 0 帧（刃朝右），右边用第 1 帧。</param>
    internal static DanmakuBullet CreateHeavyAxe(
        Vector2 start,
        Vector2 enter,
        Vector2 lift,
        Vector2 slam,
        int damage,
        bool fromLeft,
        bool strongShake,
        bool shakes)
    {
        var visual = new Vector2(190f, 80f);
        // 不透明金属是 128×80，斧眼在正中。判定收进刃身，斜向时不再用外接框胀开。
        var bullet = Create(
            HeavyAxeTypeId,
            visual,
            new Vector2(120f, 68f),
            damage,
            graze: 2f,
            indestructible: false,
            fromLeft
                ? DanmakuBulletAssets.RubyRaiderWhiteAx2Frame0
                : DanmakuBulletAssets.RubyRaiderWhiteAx2Frame1);
        var runtime = bullet.RubyRaiderRuntime!;
        runtime.Pivot = fromLeft ? new Vector2(76.5f, 39.5f) : new Vector2(112.5f, 39.5f);
        runtime.Heavy = true;
        runtime.PhaseFrom = start;
        runtime.PhaseTo = enter;
        runtime.PhaseDuration = DanmakuRubyRaiderPace.HeavyEnterSeconds;
        runtime.PeakHoldSeconds = DanmakuRubyRaiderPace.HeavyPeakSeconds;
        runtime.LiftTo = lift;
        runtime.SlamTo = slam;
        runtime.StrongShake = strongShake;
        runtime.Shakes = shakes;
        // 贴图刃口朝下。进场转到朝内，抬起转到朝上，落下再转到朝下。
        runtime.RotEnter = fromLeft ? -Mathf.Pi * 0.5f : Mathf.Pi * 0.5f;
        runtime.RotLift = fromLeft ? -Mathf.Pi : Mathf.Pi;
        runtime.RotSlam = fromLeft ? -Mathf.Tau : Mathf.Tau;
        SetPose(bullet, start, runtime.RotEnter);
        return bullet;
    }

    /// <summary>猛冲到框外沿用的时间。二次加速，末速约是平均速度的两倍。</summary>
    private const float FistApproachSeconds = 0.08f;

    /// <summary>拳顶在框外沿上卡住的时间。框同时被打开、屏幕震动。</summary>
    private const float FistImpactHoldSeconds = 0.06f;

    /// <summary>卡住后拳形回弹到原样的时间。</summary>
    private const float FistSquashRecoverSeconds = 0.1f;

    private static readonly Vector2 FistImpactSquash = new(0.8f, 1.16f);

    private const float FistArenaPunchPx = 62f;

    private static readonly Random FxRng = new();

    internal static DanmakuBullet CreateFist(
        Rect2 box,
        float columnCenterX,
        bool fromAbove,
        float frameThickness,
        Color frameColor,
        int damage)
    {
        // 贴图 30×22，指节朝右。按 <see cref="FistSpriteScale"/> 放大，判定跟贴图一样大。
        var visual = new Vector2(30f, 22f) * FistSpriteScale;
        var bullet = Create(
            FistTypeId,
            visual,
            visual,
            damage,
            graze: 2f,
            indestructible: true,
            DanmakuBulletAssets.RubyRaiderFist);
        var runtime = bullet.RubyRaiderRuntime!;
        runtime.Box = box;
        runtime.FromAbove = fromAbove;
        runtime.Direction = fromAbove ? Vector2.Down : Vector2.Up;
        runtime.FrameColor = frameColor;
        var dir = runtime.Direction;
        var halfLength = visual.X * 0.5f;
        var near = new Vector2(columnCenterX, fromAbove ? box.Position.Y : box.Position.Y + box.Size.Y);
        // 拳顶碰到框外沿时的中心。蓄力停在它后面一截，猛冲过去撞上，卡一下再打穿。
        runtime.FistContact = near - dir * (Mathf.Max(0f, frameThickness) + halfLength);
        runtime.ImpactPoint = near - dir * Mathf.Max(0f, frameThickness);
        runtime.FrameThickness = Mathf.Max(0f, frameThickness);
        var origin = runtime.FistContact - dir * 10f;
        runtime.WindupOrigin = origin;
        runtime.WindupSeconds = DanmakuRubyRaiderPace.BeatWindupSeconds;
        runtime.StrikeSeconds = DanmakuRubyRaiderPace.BeatStrikeSeconds;
        runtime.Pullback = 36f;
        var exitY = fromAbove ? box.Position.Y + box.Size.Y + 10f : box.Position.Y - 10f;
        runtime.FistExit = new Vector2(columnCenterX, exitY);
        SetPose(bullet, origin, FistRotation(dir));
        return bullet;
    }

    /// <summary>
    /// 贴图指节朝右（+X），左边那条是手腕，弯起的手指在下面。
    /// Godot 正角度顺时针，和 <see cref="Vector2.Angle"/> 一致，直接用方向角，指节就顺着击打方向。
    /// </summary>
    private static float FistRotation(Vector2 direction) => direction.Angle();

    /// <summary>
    /// 从 <paramref name="from"/> 射向 <paramref name="aim"/>，穿过瞄准点后钉进可玩区对面那条边的框里，
    /// 尖穿出框外缘 <see cref="BoltPierceOut"/>。
    /// </summary>
    internal static DanmakuBullet CreateBolt(
        Vector2 from,
        Vector2 aim,
        Rect2 bounds,
        float frameThickness,
        Color frameColor,
        int damage)
    {
        var visual = new Vector2(BoltNativeWidth, BoltNativeHeight) * BoltSpriteScale;
        // 判定是箭身，不是整张 48×38 画布。斜着飞时不再把画布外接成一块大方块。
        var hitbox = BoltShaftSize * BoltSpriteScale;
        var bullet = Create(
            BoltTypeId,
            visual,
            hitbox,
            damage,
            graze: 3f,
            indestructible: false,
            DanmakuBulletAssets.RubyRaiderBolt);
        var runtime = bullet.RubyRaiderRuntime!;
        var dir = aim - from;
        dir = dir.LengthSquared() > 0.0001f ? dir.Normalized() : Vector2.Left;
        var inside = new Vector2(
            Mathf.Clamp(aim.X, bounds.Position.X + 1f, bounds.End.X - 1f),
            Mathf.Clamp(aim.Y, bounds.Position.Y + 1f, bounds.End.Y - 1f));
        var (wall, normal) = ExitEdge(bounds, inside, dir);
        var cross = Mathf.Max(Mathf.Abs(dir.Dot(normal)), 1f / BoltWallSpanCap);
        runtime.Direction = dir;
        runtime.StickPoint = wall + dir * ((frameThickness + BoltPierceOut) / cross);
        runtime.BoltSpeed = BoltSpeed;
        runtime.Pierce = new DanmakuBoltPierce
        {
            WallPoint = wall,
            Normal = normal,
            Direction = dir,
            Thickness = frameThickness,
            FrameColor = frameColor,
            Seed = Random.Shared.Next(),
        };
        SetPose(bullet, from, BoltRotation(dir));
        return bullet;
    }

    /// <summary>射线从框内一点出发，离开可玩区的那条边：交点和朝外法线。</summary>
    private static (Vector2 Point, Vector2 Normal) ExitEdge(Rect2 bounds, Vector2 start, Vector2 dir)
    {
        var tx = dir.X > 0.0001f ? (bounds.End.X - start.X) / dir.X
            : dir.X < -0.0001f ? (bounds.Position.X - start.X) / dir.X
            : float.PositiveInfinity;
        var ty = dir.Y > 0.0001f ? (bounds.End.Y - start.Y) / dir.Y
            : dir.Y < -0.0001f ? (bounds.Position.Y - start.Y) / dir.Y
            : float.PositiveInfinity;
        if (tx <= ty)
            return (start + dir * tx, new Vector2(Mathf.Sign(dir.X), 0f));

        return (start + dir * ty, new Vector2(0f, Mathf.Sign(dir.Y)));
    }

    /// <summary>钉住时的中心：尖正好落在钉点。</summary>
    private static Vector2 BoltParkCenter(DanmakuRubyRaiderRuntime runtime) =>
        runtime.StickPoint - runtime.Direction * BoltTipLead;

    /// <summary>
    /// 贴图尖的本地角是 <see cref="BoltTipLocal"/> 的 <c>Angle</c>（左下，不是正左）。
    /// 减去这个角之后，尖才沿着飞行方向。Godot 正角度顺时针，和 <see cref="Vector2.Angle"/> 一致。
    /// </summary>
    private static float BoltRotation(Vector2 direction) =>
        (direction.LengthSquared() > 0.0001f ? direction.Angle() : Mathf.Pi) - BoltTipLocal.Angle();

    /// <summary>弹场收尾时还在飞的箭，按它会钉住的位置记下来。</summary>
    internal static void SnapBoltToPark(DanmakuBullet bullet)
    {
        if (bullet.RubyRaiderRuntime is not { Stuck: false, Pierce: not null } runtime)
            return;

        runtime.Stuck = true;
        SetPose(bullet, BoltParkCenter(runtime), BoltRotation(runtime.Direction));
    }

    internal static DanmakuBullet CreateStuckBolt(
        Vector2 center,
        float rotation,
        Vector2 visualSize,
        Vector2 hitboxSize,
        int damage,
        float graze,
        MonsterModel? source,
        string? texturePath,
        DanmakuBoltPierce? pierce)
    {
        var bullet = Create(
            BoltTypeId,
            visualSize,
            hitboxSize,
            damage,
            graze,
            indestructible: false,
            BoltTexture(texturePath));
        bullet.DamageSource = source;
        var runtime = bullet.RubyRaiderRuntime!;
        runtime.Stuck = true;
        runtime.Pierce = pierce;
        if (pierce != null)
            runtime.Direction = pierce.Direction;
        SetPose(bullet, center, rotation);
        return bullet;
    }

    /// <summary>
    /// 插上和下一场嵌回都用发射时的 <c>ruby_raider_bolt</c>。空路径不能再靠手绘箭身，否则复原箭隐形。
    /// </summary>
    internal static string BoltTexture(string? texturePath) =>
        string.IsNullOrEmpty(texturePath) ? DanmakuBulletAssets.RubyRaiderBolt : texturePath;

    internal static DanmakuBullet CreateDash(Vector2 center, float rotation, int damage)
    {
        // 沿突进方向的窄刃。魂心约 16px，厚度只比它略宽，长度盖住身体中线经过的那一段。
        var bullet = Create(DashTypeId, new Vector2(64f, 20f), new Vector2(64f, 20f), damage, graze: 2f, indestructible: true);
        SetPose(bullet, center, rotation);
        return bullet;
    }

    /// <summary>返回 true 表示该弹本帧应离开弹场。</summary>
    internal static bool Tick(DanmakuBullet bullet, float delta)
    {
        var runtime = bullet.RubyRaiderRuntime;
        if (runtime == null)
            return true;

        if (bullet.TypeId == SwingAxeTypeId)
            return TickSwing(bullet, runtime, delta);

        if (bullet.TypeId == HeavyAxeTypeId)
            return TickHeavy(bullet, runtime, delta);

        if (bullet.TypeId == FistTypeId)
            return TickFist(bullet, runtime, delta);

        if (bullet.TypeId == BoltTypeId)
            return TickBolt(bullet, runtime, delta);

        return bullet.Consumed;
    }

    internal static void SetPose(DanmakuBullet bullet, Vector2 center, float rotation)
    {
        var pivot = bullet.RubyRaiderRuntime?.Pivot ?? Vector2.Zero;
        if (pivot == Vector2.Zero)
            pivot = bullet.VisualSize * 0.5f;

        bullet.Position = center - pivot;
        bullet.RotationRadians = rotation;
        if (bullet.RubyRaiderRuntime is { } runtime)
        {
            runtime.Center = center;
            runtime.Rotation = rotation;
        }
    }

    /// <summary>GameMaker <c>image_angle += 45</c> 是屏幕逆时针。Godot 正角度顺时针，所以这里减。</summary>
    private const float SwingSpinRadians = -Mathf.Pi * 0.25f;

    /// <summary><c>obj_axebullet</c> Step：未抓住时每 3 帧转一次。本弹幕没有抓住。</summary>
    private const float SwingSpinSeconds = 3f / SwingLogicFps;

    /// <summary>挥舞斧出手后多久回到正常速度。</summary>
    private const float SwingEaseInSeconds = 0.3f;

    /// <summary>刚出手时的速度比例。</summary>
    private const float SwingEaseInFloor = 0.35f;

    /// <summary>旋转时判定外接框的最大半宽：判定对角线的一半。</summary>
    internal static float SwingAxeReach => new Vector2(31f, 23f).Length() * SpriteScale * 0.5f;

    private static bool TickSwing(DanmakuBullet bullet, DanmakuRubyRaiderRuntime runtime, float delta)
    {
        if (delta < 0f)
            delta = 0f;

        if (runtime.ThrowTime < runtime.ThrowSeconds)
        {
            TickSwingThrow(bullet, runtime, delta);
            return false;
        }

        // 出手头一小段把时间放慢，弧线形状不变，只是刚飞出来时慢，给贴着右缘的灵魂反应的空当。
        runtime.PhaseTime += delta;
        var ease = Mathf.SmoothStep(0f, 1f, Mathf.Clamp(runtime.PhaseTime / SwingEaseInSeconds, 0f, 1f));
        var step = delta * Mathf.Lerp(SwingEaseInFloor, 1f, ease);

        // 与 GM 末步相同：先把重力加进速度，再用新速度位移。重力只在 +X。
        runtime.Velocity += new Vector2(runtime.Gravity, 0f) * step;
        var next = runtime.Center + runtime.Velocity * step;
        runtime.SpinTime += delta;
        var rotation = runtime.Rotation;
        while (runtime.SpinTime >= SwingSpinSeconds)
        {
            runtime.SpinTime -= SwingSpinSeconds;
            rotation += SwingSpinRadians;
        }

        SetPose(bullet, next, rotation);
        return next.X >= runtime.DestroyX;
    }

    /// <summary>
    /// 斧手到弧线起点的一段 Hermite 曲线：出手往上抛，到达时的切线等于弧线刚开始的速度，
    /// 两段接上不折角也不突然变速。斧子照常每 3 帧转 45°。
    /// </summary>
    private static void TickSwingThrow(DanmakuBullet bullet, DanmakuRubyRaiderRuntime runtime, float delta)
    {
        runtime.ThrowTime = Mathf.Min(runtime.ThrowTime + delta, runtime.ThrowSeconds);
        var duration = Mathf.Max(0.01f, runtime.ThrowSeconds);
        var u = runtime.ThrowTime / duration;
        var p0 = runtime.ThrowFrom;
        var p1 = runtime.ThrowTo;
        var span = p1 - p0;
        var m0 = span + new Vector2(0f, -span.Length() * SwingThrowLoft);
        var m1 = runtime.Velocity * SwingEaseInFloor * duration;
        var u2 = u * u;
        var u3 = u2 * u;
        var pos = p0 * (2f * u3 - 3f * u2 + 1f)
            + m0 * (u3 - 2f * u2 + u)
            + p1 * (-2f * u3 + 3f * u2)
            + m1 * (u3 - u2);

        runtime.SpinTime += delta;
        var rotation = runtime.Rotation;
        while (runtime.SpinTime >= SwingSpinSeconds)
        {
            runtime.SpinTime -= SwingSpinSeconds;
            rotation += SwingSpinRadians;
        }

        SetPose(bullet, pos, rotation);
    }

    private static bool TickHeavy(DanmakuBullet bullet, DanmakuRubyRaiderRuntime runtime, float delta)
    {
        if (runtime.Phase >= 4)
            return true;

        runtime.PhaseTime += delta;
        var u = runtime.PhaseDuration <= 0f
            ? 1f
            : Mathf.Clamp(runtime.PhaseTime / runtime.PhaseDuration, 0f, 1f);
        var shaped = runtime.Phase == 3 ? u * u : Mathf.SmoothStep(0f, 1f, u);
        var pos = runtime.PhaseFrom.Lerp(runtime.PhaseTo, shaped);
        if (runtime.StrongShake)
        {
            runtime.ShakeTime += delta;
            var amp = runtime.Phase == 3 ? 7f : 3f;
            pos += new Vector2(
                Mathf.Sin(runtime.ShakeTime * 22f) * amp,
                Mathf.Sin(runtime.ShakeTime * 31f + 1.2f) * amp * 0.55f);
        }
        var rotFrom = runtime.Phase is 0 or 1 ? runtime.RotEnter : runtime.RotLift;
        var rotTo = runtime.Phase switch
        {
            0 => runtime.RotEnter,
            1 or 2 => runtime.RotLift,
            _ => runtime.RotSlam,
        };
        SetPose(bullet, pos, Mathf.Lerp(rotFrom, rotTo, shaped));

        if (u < 1f)
            return false;

        runtime.Phase++;
        runtime.PhaseTime = 0f;
        runtime.PhaseFrom = runtime.PhaseTo;
        if (runtime.Phase == 1)
        {
            runtime.PhaseTo = runtime.LiftTo;
            runtime.PhaseDuration = DanmakuRubyRaiderPace.HeavyLiftSeconds;
        }
        else if (runtime.Phase == 2)
        {
            runtime.PhaseTo = runtime.LiftTo;
            runtime.PhaseDuration = runtime.PeakHoldSeconds;
        }
        else if (runtime.Phase == 3)
        {
            runtime.PhaseTo = runtime.SlamTo;
            runtime.PhaseDuration = DanmakuRubyRaiderPace.HeavySlamSeconds;
            if (runtime.Shakes)
                ShakeSlam(runtime.StrongShake);
        }
        else
        {
            return true;
        }

        return false;
    }

    private static bool TickFist(DanmakuBullet bullet, DanmakuRubyRaiderRuntime runtime, float delta)
    {
        if (!runtime.WindupDone)
        {
            runtime.PhaseTime += delta;
            var wind = runtime.WindupSeconds <= 0f
                ? 1f
                : Mathf.Clamp(runtime.PhaseTime / runtime.WindupSeconds, 0f, 1f);
            var pulled = runtime.WindupOrigin - runtime.Direction * runtime.Pullback * Mathf.SmoothStep(0f, 1f, wind);
            SetPose(bullet, pulled, FistRotation(runtime.Direction));
            if (wind < 1f)
                return false;

            runtime.WindupDone = true;
            runtime.PhaseTime = 0f;
            runtime.FistPulled = pulled;
        }

        runtime.PhaseTime += delta;
        var t = runtime.PhaseTime;
        var rotation = FistRotation(runtime.Direction);
        if (t < FistApproachSeconds)
        {
            var k = t / FistApproachSeconds;
            SetPose(bullet, runtime.FistPulled.Lerp(runtime.FistContact, k * k), rotation);
            return false;
        }

        if (!runtime.Shifted)
            LandFist(runtime);

        var held = t - FistApproachSeconds;
        if (held < FistImpactHoldSeconds)
        {
            // 卡住时顺着框边细抖，越到后面越小。
            var damp = 1f - held / FistImpactHoldSeconds;
            var side = new Vector2(-runtime.Direction.Y, runtime.Direction.X);
            var jitter = side * Mathf.Sin(held * 190f) * 3f * damp;
            runtime.Squash = FistImpactSquash;
            SetPose(bullet, runtime.FistContact + jitter, rotation);
            return false;
        }

        var through = t - FistApproachSeconds - FistImpactHoldSeconds;
        var throughSeconds = Mathf.Max(0.05f, runtime.StrikeSeconds - FistApproachSeconds - FistImpactHoldSeconds);
        var p = Mathf.Clamp(through / throughSeconds, 0f, 1f);
        var recover = Mathf.Clamp(through / FistSquashRecoverSeconds, 0f, 1f);
        var squash = FistImpactSquash.Lerp(Vector2.One, 1f - (1f - recover) * (1f - recover));
        // 破框那一下最快，往后减速，像拳头的劲被框吃掉一部分。
        var eased = 1f - (1f - p) * (1f - p);
        SetPose(bullet, runtime.FistContact.Lerp(runtime.FistExit, eased), rotation);

        // 收势前就开始淡出，停稳后再淡完。淡过一段就不再伤人，免得躲开了又被快没了的拳蹭到。
        var fadeStart = Mathf.Max(0f, throughSeconds - FistFadeLeadSeconds);
        var fade = Mathf.Clamp((through - fadeStart) / FistFadeSeconds, 0f, 1f);
        runtime.FistAlpha = 1f - Mathf.SmoothStep(0f, 1f, fade);
        runtime.FistSpent = fade > FistHarmlessFade;
        runtime.Squash = squash * (1f + FistFadeGrow * fade);
        return fade >= 1f;
    }

    /// <summary>淡出总长。前 <see cref="FistFadeLeadSeconds"/> 和打穿的尾巴重叠，剩下的在终点停着淡完。</summary>
    private const float FistFadeSeconds = FistFadeLeadSeconds + DanmakuRubyRaiderPace.BeatFadeOverrunSeconds;

    private const float FistFadeLeadSeconds = 0.14f;

    private const float FistHarmlessFade = 0.35f;

    /// <summary>淡出时稍微胀开一点，像劲散掉了。</summary>
    private const float FistFadeGrow = 0.08f;

    /// <summary>拳顶撞上框外沿：框硬推带回弹、屏幕震、撞击声，冲击特效交给下一次视觉同步去画。</summary>
    private static void LandFist(DanmakuRubyRaiderRuntime runtime)
    {
        runtime.Shifted = true;
        runtime.ImpactFxPending = true;
        DanmakuArenaShift.ApplyPunch(DanmakuArenaHost.Arena, runtime.Direction * FistArenaPunchPx);
        NGame.Instance?.ScreenShake(
            ShakeStrength.Medium,
            ShakeDuration.Short,
            runtime.Direction.Angle() * 180f / Mathf.Pi);
        DanmakuCombatSounds.PlayColonImpact(1.2f);
        DanmakuCombatSounds.PlayPhrogLandImpact();
    }

    /// <summary>方向在出手时定死，飞行中不再按剩余距离重算，角度不会来回跳。</summary>
    private static bool TickBolt(DanmakuBullet bullet, DanmakuRubyRaiderRuntime runtime, float delta)
    {
        if (runtime.Stuck)
            return false;

        var dir = runtime.Direction;
        var park = BoltParkCenter(runtime);
        var remaining = (park - runtime.Center).Dot(dir);
        var step = runtime.BoltSpeed * delta;
        if (remaining <= step)
        {
            runtime.Stuck = true;
            SetPose(bullet, park, BoltRotation(dir));
            NGame.Instance?.ScreenShake(ShakeStrength.Weak, ShakeDuration.Short, dir.Angle() * 180f / Mathf.Pi);
            DanmakuCombatSounds.PlayBoltStick();
            return false;
        }

        SetPose(bullet, runtime.Center + dir * step, BoltRotation(dir));
        return false;
    }

    private static void ShakeSlam(bool strong)
    {
        if (!strong)
        {
            NGame.Instance?.ScreenShake(ShakeStrength.Medium, ShakeDuration.Short, 90f);
            return;
        }

        NGame.Instance?.ScreenShake(ShakeStrength.Strong, ShakeDuration.Normal, 90f);
        NGame.Instance?.DoHitStop(ShakeStrength.Weak, ShakeDuration.Short);
    }

    private static DanmakuBullet Create(
        string typeId,
        Vector2 visualSize,
        Vector2 hitboxSize,
        int damage,
        float graze,
        bool indestructible,
        string texturePath = "") =>
        new()
        {
            TypeId = typeId,
            Position = Vector2.Zero,
            Velocity = Vector2.Zero,
            VisualSize = visualSize,
            HitboxSize = hitboxSize,
            TexturePath = texturePath,
            GrazePoints = graze,
            Indestructible = indestructible,
            Damage = damage,
            RubyRaiderRuntime = new DanmakuRubyRaiderRuntime
            {
                Pivot = visualSize * 0.5f,
            },
        };

    /// <summary>
    /// 贴图缺失时的拳。多边形按指节朝左画，再水平翻到朝右，和 <c>spr_ruby_fist</c> 同向。
    /// </summary>
    private static void AddFistArt(Control host)
    {
        var size = host.Size;
        if (size.X < 1f || size.Y < 1f)
            size = new Vector2(30f, 22f) * FistSpriteScale;

        var root = new Control
        {
            Name = "FistArt",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = new Vector2(size.X, 0f),
            Scale = new Vector2(-1f, 1f),
        };
        host.AddChildSafely(root);

        var x = size.X;
        var y = size.Y;
        var ink = new Color("1c1a22");
        Poly(root, ink, V(x * 0.02f, y * 0.28f), V(x * 0.22f, y * 0.08f), V(x * 0.22f, y * 0.42f));
        Poly(root, ink, V(x * 0.16f, y * 0.04f), V(x * 0.40f, y * 0.0f), V(x * 0.40f, y * 0.30f), V(x * 0.16f, y * 0.28f));
        Poly(root, ink, V(x * 0.34f, y * 0.0f), V(x * 0.56f, y * 0.02f), V(x * 0.56f, y * 0.28f), V(x * 0.34f, y * 0.26f));
        Poly(root, ink, V(x * 0.50f, y * 0.06f), V(x * 0.70f, y * 0.10f), V(x * 0.70f, y * 0.34f), V(x * 0.50f, y * 0.30f));
        Poly(root, SkinShade, V(x * 0.06f, y * 0.34f), V(x * 0.20f, y * 0.16f), V(x * 0.20f, y * 0.46f));
        Poly(root, Skin, V(x * 0.18f, y * 0.10f), V(x * 0.38f, y * 0.06f), V(x * 0.38f, y * 0.32f), V(x * 0.18f, y * 0.34f));
        Poly(root, Skin, V(x * 0.36f, y * 0.06f), V(x * 0.54f, y * 0.08f), V(x * 0.54f, y * 0.32f), V(x * 0.36f, y * 0.30f));
        Poly(root, SkinShade, V(x * 0.52f, y * 0.12f), V(x * 0.66f, y * 0.16f), V(x * 0.66f, y * 0.36f), V(x * 0.52f, y * 0.34f));
        Poly(root, ink, V(x * 0.14f, y * 0.30f), V(x * 0.92f, y * 0.22f), V(x * 0.96f, y * 0.78f), V(x * 0.18f, y * 0.86f));
        Poly(root, Skin, V(x * 0.20f, y * 0.36f), V(x * 0.86f, y * 0.30f), V(x * 0.88f, y * 0.72f), V(x * 0.24f, y * 0.78f));
        Poly(root, SkinShade, V(x * 0.48f, y * 0.34f), V(x * 0.84f, y * 0.32f), V(x * 0.86f, y * 0.70f), V(x * 0.52f, y * 0.66f));
    }

    private static Vector2 V(float x, float y) => new(x, y);

    private static void Poly(Control parent, Color color, params Vector2[] points) =>
        parent.AddChildSafely(new Polygon2D
        {
            Color = color,
            Polygon = points,
        });
}

internal sealed class DanmakuRubyRaiderRuntime
{
    internal Vector2 Center;

    internal Vector2 Pivot;

    internal float Rotation;

    internal float RotEnter;

    internal float RotLift;

    internal float RotSlam;

    /// <summary>挥舞斧的像素/秒速度。重力只改 X。</summary>
    internal Vector2 Velocity;

    /// <summary>向右的加速度（像素/秒²），对应 <c>gravity_direction = 0</c>。</summary>
    internal float Gravity;

    /// <summary>中心 X 达到这条线就销毁（可玩区右缘之外）。</summary>
    internal float DestroyX;

    /// <summary>累计到 <c>3/30</c> 秒转 45°。</summary>
    internal float SpinTime;

    internal bool Heavy;

    internal int Phase;

    internal float PhaseTime;

    internal Vector2 PhaseFrom;

    internal Vector2 PhaseTo;

    internal float PhaseDuration;

    internal Vector2 LiftTo;

    internal Vector2 SlamTo;

    internal bool StrongShake;

    internal bool Shakes;

    /// <summary>抬到顶之后停住，再落下。0 表示没有这一拍。</summary>
    internal float PeakHoldSeconds;

    /// <summary>d≥1 大力挥舞时斧身自己抖，和屏幕震动叠在一起。</summary>
    internal float ShakeTime;

    internal Vector2 WindupOrigin;

    internal float WindupSeconds;

    internal float StrikeSeconds;

    internal float Pullback;

    internal bool WindupDone;

    internal Vector2 Direction;

    internal Vector2 FistPulled;

    internal Vector2 FistContact;

    internal Vector2 FistExit;

    /// <summary>拳顶撞上的框外沿那一点（弹场坐标）。</summary>
    internal Vector2 ImpactPoint;

    internal float FrameThickness;

    internal Color FrameColor;

    /// <summary>撞框当帧置位，视觉同步画完冲击特效后清掉。</summary>
    internal bool ImpactFxPending;

    /// <summary>拳形挤压。X 顺着击打方向。</summary>
    internal Vector2 Squash = Vector2.One;

    internal float FistAlpha = 1f;

    /// <summary>拳已经淡下去，不再算碰撞。</summary>
    internal bool FistSpent;

    internal Vector2 ThrowFrom;

    internal Vector2 ThrowTo;

    /// <summary>挥舞斧从斧手甩到弧线起点的时长。0 表示直接从起点出生。</summary>
    internal float ThrowSeconds;

    internal float ThrowTime;

    internal bool FromAbove;

    internal bool Shifted;

    internal Rect2 Box;

    internal Vector2 StickPoint;

    internal bool Stuck;

    internal float BoltSpeed;

    /// <summary>弩箭钉进框的穿孔。弩箭的飞行方向存在 <see cref="Direction"/>。</summary>
    internal DanmakuBoltPierce? Pierce;
}

/// <summary>弩箭在框上的穿孔。出手时定下，跨回合嵌回时原样带回，裂纹按种子重画，不会每回合换样子。</summary>
internal sealed class DanmakuBoltPierce
{
    /// <summary>可玩区边上的入孔点（弹场坐标）。</summary>
    internal Vector2 WallPoint;

    /// <summary>朝框外的单位法线。</summary>
    internal Vector2 Normal;

    internal Vector2 Direction;

    internal float Thickness;

    internal Color FrameColor;

    internal int Seed;
}

/// <summary>插在战斗框上的弩箭。弹场清掉后仍记住，下一场弹幕再嵌回去。</summary>
internal static class DanmakuRubyRaiderBolts
{
    private sealed class StuckBolt
    {
        internal Vector2 Center;

        internal float Rotation;

        internal Vector2 VisualSize;

        internal Vector2 HitboxSize;

        internal int Damage;

        internal float Graze;

        internal MonsterModel? Source;
        internal DanmakuBulletKey? NetworkKey;

        /// <summary>与发射时相同，指向 <c>ruby_raider_bolt.png</c>。</summary>
        internal string TexturePath = "";

        internal DanmakuBoltPierce? Pierce;
    }

    private static readonly List<StuckBolt> Records = [];

    internal static void Register() =>
        MegaCrit.Sts2.Core.Combat.CombatManager.Instance!.CombatEnded += _ => Records.Clear();

    internal static void Restore(DanmakuBulletField field)
    {
        if (Records.Count == 0)
            return;

        foreach (var record in Records)
        {
            var bullet = DanmakuRubyRaiderBullets.CreateStuckBolt(
                record.Center,
                record.Rotation,
                record.VisualSize,
                record.HitboxSize,
                record.Damage,
                record.Graze,
                record.Source,
                record.TexturePath,
                record.Pierce);
            if (record.NetworkKey is { } key)
                bullet.NetworkKey = key with { Restoration = key.Restoration + 1 };
            field.Spawn(bullet, record.Source, "ruby.restored.bolt");
        }
    }

    /// <summary>这场弹幕结束时以场上还在的弩箭为准。取消掉的不再留下。</summary>
    internal static void Capture(DanmakuBulletField field)
    {
        var next = new List<StuckBolt>();
        field.ForEachUnconsumed(bullet =>
        {
            if (bullet.TypeId != DanmakuRubyRaiderBullets.BoltTypeId)
                return;

            var runtime = bullet.RubyRaiderRuntime;
            if (runtime == null)
                return;

            DanmakuRubyRaiderBullets.SnapBoltToPark(bullet);
            if (!runtime.Stuck && !field.PlayableBounds.HasPoint(runtime.Center))
                return;

            next.Add(new StuckBolt
            {
                Center = runtime.Center,
                Rotation = bullet.RotationRadians,
                VisualSize = bullet.VisualSize,
                HitboxSize = bullet.HitboxSize,
                Damage = bullet.Damage,
                Graze = bullet.GrazePoints,
                Source = bullet.DamageSource,
                NetworkKey = bullet.NetworkKey,
                TexturePath = DanmakuRubyRaiderBullets.BoltTexture(bullet.TexturePath),
                Pierce = runtime.Pierce,
            });
        });

        Records.Clear();
        Records.AddRange(next);
    }
}
