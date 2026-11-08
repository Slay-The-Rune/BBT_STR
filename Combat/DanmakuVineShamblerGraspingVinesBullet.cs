using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// 紧绕藤蔓：从框边沿预瞄曲线探出，圆头收尖，伸直后轻摆，结束时抽回并掉碎片。
/// 判定贴着藤身，比亮芯略窄；外层光晕只擦弹。
/// </summary>
internal static class DanmakuVineShamblerGraspingVinesBullet
{
    internal const string TypeId = "vine_shambler_grasp";

    private static readonly Vector2 Offscreen = new(-100000f, -100000f);

    private static readonly Vector2[] LeafShape =
    [
        new(0f, 0f),
        new(4.2f, -2.4f),
        new(11f, -1.1f),
        new(15f, 0f),
        new(11f, 1.1f),
        new(4.2f, 2.4f),
    ];

    private static readonly Vector2[] ScaleChipShape =
    [
        new(0f, 0f),
        new(5.2f, -3.1f),
        new(11.4f, -1f),
        new(13.2f, 1.6f),
        new(7.4f, 3.3f),
        new(2.1f, 1.5f),
    ];

    private static readonly Vector2[] SplinterShape =
    [
        new(0f, 0f),
        new(7f, -1.3f),
        new(12f, 0.2f),
        new(6f, 1.4f),
    ];

    private static Curve? _taper;

    internal static DanmakuBullet Create(
        Rect2 bounds,
        DanmakuVineSide side,
        float along,
        Vector2 aim,
        int damage)
    {
        var rng = Random.Shared;
        var inward = Inward(side);
        var anchor = Anchor(bounds, side, along, rng);
        return CreateFromAnchor(bounds, anchor, inward, aim, damage, rng);
    }

    /// <summary>
    /// 大啃专用。根落在当前多边形朝该边的轮廓上，而不是轴对齐矩形上。
    /// 框接着转时，<see cref="ApplyBoxSpin"/> 把整根藤和这个根一起拧过去。
    /// </summary>
    internal static DanmakuBullet CreateOnPolygon(
        IReadOnlyList<Vector2> polygon,
        Rect2 bounds,
        DanmakuVineSide side,
        float along,
        Vector2 aim,
        int damage)
    {
        var rng = Random.Shared;
        var inward = Inward(side);
        var anchor = polygon.Count >= 3
            ? AnchorOnPolygon(polygon, side, along, rng)
            : Anchor(bounds, side, along, rng);
        return CreateFromAnchor(bounds, anchor, inward, aim, damage, rng);
    }

    private static List<SpinSnapshot>? _boxSpin;

    /// <summary>记下场上每根藤现在的姿态。接下来的角度都相对这一下，不叠加上一次的转角。</summary>
    internal static void BeginBoxSpin(DanmakuBulletField field)
    {
        var poses = new List<SpinSnapshot>();
        field.ForEachUnconsumed(bullet =>
        {
            if (bullet.TypeId != TypeId || bullet.GraspingVinesRuntime is not { } runtime)
                return;

            poses.Add(new SpinSnapshot(
                bullet,
                runtime.Anchor,
                runtime.ControlA,
                runtime.ControlB,
                runtime.Aim,
                runtime.Inward));
        });
        _boxSpin = poses;
    }

    /// <summary>和战斗框同一套旋转：绕重心、正角为逆时针。判定跟着描边走。</summary>
    internal static void ApplyBoxSpin(DanmakuBulletField field, Vector2 pivot, float ccwRadians)
    {
        _ = field;
        if (_boxSpin == null)
            return;

        foreach (var pose in _boxSpin)
        {
            var bullet = pose.Bullet;
            if (bullet.Consumed || bullet.GraspingVinesRuntime is not { } runtime)
                continue;

            runtime.Anchor = SpinPoint(pose.Anchor, pivot, ccwRadians);
            runtime.ControlA = SpinPoint(pose.ControlA, pivot, ccwRadians);
            runtime.ControlB = SpinPoint(pose.ControlB, pivot, ccwRadians);
            runtime.Aim = SpinPoint(pose.Aim, pivot, ccwRadians);
            var inward = pose.Inward.Rotated(-ccwRadians);
            runtime.Inward = inward.LengthSquared() > 0.0001f ? inward.Normalized() : pose.Inward;
            RefreshDrawn(bullet, runtime);
        }
    }

    /// <summary>
    /// 根若还离着当前轮廓一截，就整根滑到最近的边上。被咬掉的那段边不能再挂着藤。
    /// 已经贴在边上的（含探出框外那一点）不动。
    /// </summary>
    internal static void SnapRootsToEdge(DanmakuBulletField field, IReadOnlyList<Vector2> polygon)
    {
        if (polygon.Count < 3)
            return;

        var outside = DanmakuVineShamblerGraspingVinesConstants.AnchorOutsidePx;
        var keep = (outside + 6f) * (outside + 6f);
        field.ForEachUnconsumed(bullet =>
        {
            if (bullet.TypeId != TypeId || bullet.Consumed || bullet.GraspingVinesRuntime is not { } runtime)
                return;
            if (!DanmakuVineShamblerChompGeometry.TryProjectToEdge(polygon, runtime.Anchor, out var edge, out var outward))
                return;
            if (runtime.Anchor.DistanceSquaredTo(edge) <= keep)
                return;

            var seated = outward.LengthSquared() > 0.0001f ? edge + outward * outside : edge;
            var delta = seated - runtime.Anchor;
            if (delta.LengthSquared() < 1f)
                return;

            runtime.Anchor = seated;
            runtime.ControlA += delta;
            runtime.ControlB += delta;
            runtime.Aim += delta;
            SlideSpinSnapshot(bullet, delta);
            RefreshDrawn(bullet, runtime);
        });
    }

    private static void SlideSpinSnapshot(DanmakuBullet bullet, Vector2 delta)
    {
        if (_boxSpin == null)
            return;

        for (var i = 0; i < _boxSpin.Count; i++)
        {
            if (_boxSpin[i].Bullet != bullet)
                continue;

            var pose = _boxSpin[i];
            _boxSpin[i] = pose with
            {
                Anchor = pose.Anchor + delta,
                ControlA = pose.ControlA + delta,
                ControlB = pose.ControlB + delta,
                Aim = pose.Aim + delta,
            };
            return;
        }
    }

    private static void RefreshDrawn(DanmakuBullet bullet, DanmakuVineShamblerGraspingVinesRuntime runtime)
    {
        bullet.Position = runtime.Anchor;
        FillBase(runtime);
        RebuildDrawn(runtime);
        if (runtime.Visual is { Root: { } root } visual && GodotObject.IsInstanceValid(root))
        {
            visual.Telegraph.Points = (Vector2[])runtime.Base.Clone();
            SyncVisual(root, bullet);
        }
    }

    internal static void EndBoxSpin() => _boxSpin = null;

    private static Vector2 SpinPoint(Vector2 point, Vector2 pivot, float ccwRadians) =>
        pivot + (point - pivot).Rotated(-ccwRadians);

    private readonly record struct SpinSnapshot(
        DanmakuBullet Bullet,
        Vector2 Anchor,
        Vector2 ControlA,
        Vector2 ControlB,
        Vector2 Aim,
        Vector2 Inward);

    private static DanmakuBullet CreateFromAnchor(
        Rect2 bounds,
        Vector2 anchor,
        Vector2 inward,
        Vector2 aim,
        int damage,
        Random rng)
    {
        aim = EnsureReach(bounds, anchor, inward, aim);

        var bulgeSign = rng.Next(2) == 0 ? -1f : 1f;
        var bulge = Mathf.Lerp(
            DanmakuVineShamblerGraspingVinesConstants.BulgeMinPx,
            DanmakuVineShamblerGraspingVinesConstants.BulgeMaxPx,
            (float)rng.NextDouble()) * bulgeSign;

        BuildControls(anchor, aim, inward, bulge, out var controlA, out var controlB);

        var runtime = new DanmakuVineShamblerGraspingVinesRuntime
        {
            Anchor = anchor,
            ControlA = controlA,
            ControlB = controlB,
            Aim = aim,
            Inward = inward,
            HookSign = bulgeSign,
            Bulge = bulge,
            WobblePhase = (float)rng.NextDouble() * Mathf.Tau,
            SwayPhase = (float)rng.NextDouble() * Mathf.Tau,
            Shade = Mathf.Lerp(0.92f, 1.08f, (float)rng.NextDouble()),
        };

        FillBase(runtime);

        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = anchor,
            Velocity = Vector2.Zero,
            VisualSize = new Vector2(8f, 8f),
            HitboxSize = new Vector2(
                DanmakuVineShamblerGraspingVinesConstants.HitRootPx,
                DanmakuVineShamblerGraspingVinesConstants.HitRootPx),
            TexturePath = string.Empty,
            GrazePoints = DanmakuVineShamblerGraspingVinesConstants.GrazePoints,
            Indestructible = true,
            Damage = damage,
            GraspingVinesRuntime = runtime,
        };
    }

    internal static bool CanDamage(DanmakuBullet bullet) =>
        IsHot(bullet)
        && (bullet.Damage > 0 || (bullet.GraspingVinesRuntime?.ConstrictOnHit ?? 0) > 0);

    /// <summary>
    /// 蛇行扼杀者借用这根藤：预瞄和伸出时追灵魂，身体画成麻花双股，
    /// 碰到人加紧缠而不是另算一套藤的规则。着色改成红蛇皮，紧绕藤蔓仍是绿的。
    /// </summary>
    internal static void ConfigureStrangler(
        DanmakuBullet bullet,
        bool chase,
        bool braid,
        int constrictOnHit,
        DanmakuSoul? chaseTarget = null)
    {
        if (bullet.GraspingVinesRuntime is not { } runtime)
            return;

        runtime.ChaseSoul = chase;
        runtime.Braid = braid;
        runtime.ConstrictOnHit = constrictOnHit;
        runtime.SnakeSkin = true;
        runtime.ChaseTarget = chaseTarget;
    }

    /// <summary>
    /// 改这一根的节奏：预瞄多久、什么时候锁定、伸多快、停多久、最远伸到哪。
    /// 锁定以后预瞄线定住不动，玩家看着线躲；伸出时不再追。
    /// </summary>
    internal static void ConfigureTiming(
        DanmakuBullet bullet,
        float telegraphSeconds,
        float chaseLockAfterSeconds,
        float growSeconds,
        float holdSeconds,
        float maxReachPx,
        bool lead)
    {
        if (bullet.GraspingVinesRuntime is not { } runtime)
            return;

        runtime.TelegraphSeconds = telegraphSeconds;
        runtime.ChaseLockAfterSeconds = chaseLockAfterSeconds;
        runtime.GrowSeconds = growSeconds;
        runtime.HoldSeconds = holdSeconds;
        runtime.MaxReachPx = maxReachPx;
        runtime.ChaseLead = lead;
        runtime.Aim = LimitReach(runtime, runtime.Aim);
        BuildControls(runtime.Anchor, runtime.Aim, runtime.Inward, runtime.Bulge, out var controlA, out var controlB);
        runtime.ControlA = controlA;
        runtime.ControlB = controlB;
        FillBase(runtime);
    }

    private static Vector2 LimitReach(DanmakuVineShamblerGraspingVinesRuntime runtime, Vector2 aim)
    {
        var max = runtime.MaxReachPx;
        if (max <= 0f)
            return aim;

        var span = aim - runtime.Anchor;
        return span.LengthSquared() > max * max ? runtime.Anchor + span.Normalized() * max : aim;
    }

    internal static bool CanGraze(DanmakuBullet bullet) => IsHot(bullet);

    internal static bool IsHot(DanmakuBullet bullet) =>
        bullet.GraspingVinesRuntime is { Phase: DanmakuGraspingVinePhase.Grow or DanmakuGraspingVinePhase.Hold };

    /// <summary>预瞄、伸出、停留都还占着场。大啃要等这段结束再还原框。</summary>
    internal static bool IsPlaying(DanmakuBullet bullet) =>
        bullet.GraspingVinesRuntime is
        {
            Phase: DanmakuGraspingVinePhase.Telegraph
                or DanmakuGraspingVinePhase.Grow
                or DanmakuGraspingVinePhase.Hold
        };

    internal static bool TickMotion(DanmakuBullet bullet, float delta)
    {
        var runtime = bullet.GraspingVinesRuntime;
        if (runtime == null)
            return true;

        runtime.Time += delta;
        runtime.PhaseElapsed += delta;
        FollowSoul(runtime);

        switch (runtime.Phase)
        {
            case DanmakuGraspingVinePhase.Telegraph
                when runtime.PhaseElapsed >= runtime.TelegraphSeconds:
                Enter(runtime, DanmakuGraspingVinePhase.Grow);
                DanmakuCombatSounds.PlayScratch();
                break;
            case DanmakuGraspingVinePhase.Grow
                when runtime.PhaseElapsed >= runtime.GrowSeconds:
                Enter(runtime, DanmakuGraspingVinePhase.Hold);
                break;
            case DanmakuGraspingVinePhase.Hold
                when runtime.PhaseElapsed >= runtime.HoldSeconds:
                RebuildDrawn(runtime);
                SpawnDebris(runtime);
                DanmakuCombatSounds.PlayColonFragmentDrop();
                Enter(runtime, DanmakuGraspingVinePhase.Snap);
                break;
            case DanmakuGraspingVinePhase.Snap
                when runtime.PhaseElapsed >= DanmakuVineShamblerGraspingVinesConstants.SnapSeconds:
                Enter(runtime, DanmakuGraspingVinePhase.Debris);
                break;
            case DanmakuGraspingVinePhase.Debris
                when runtime.PhaseElapsed >= DanmakuVineShamblerGraspingVinesConstants.DebrisSeconds:
                TickDebris(runtime, delta);
                return true;
        }

        TickDebris(runtime, delta);
        RebuildDrawn(runtime);
        return false;
    }

    internal static Control CreateVisual(DanmakuBullet data)
    {
        var node = new Control
        {
            Name = $"Bullet_{TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = Vector2.Zero,
        };

        var visual = new VineVisual(node);
        if (data.GraspingVinesRuntime is { } runtime)
        {
            runtime.Visual = visual;
            visual.Telegraph.Points = (Vector2[])runtime.Base.Clone();
        }

        SyncVisual(node, data);
        return node;
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        _ = node;
        var runtime = data.GraspingVinesRuntime;
        var visual = runtime?.Visual;
        if (runtime == null || visual == null)
            return;

        var growth = Growth01(runtime);
        var showBody = runtime.DrawnCount >= 2
            && runtime.Phase is not DanmakuGraspingVinePhase.Telegraph and not DanmakuGraspingVinePhase.Debris;
        ApplyLine(visual.Glow, runtime.Drawn, runtime.DrawnCount, showBody);
        ApplyLine(visual.Shadow, runtime.Drawn, runtime.DrawnCount, showBody);
        if (runtime.Braid)
        {
            visual.Body.Width = runtime.SnakeSkin ? 8f : 6.5f;
            visual.Mate.Width = runtime.SnakeSkin ? 7.5f : 6.5f;
            visual.Glow.Width = runtime.SnakeSkin ? 16f : 14f;
            ApplyBraidStrand(visual.Body, runtime, 1f, showBody);
            ApplyBraidStrand(visual.Mate, runtime, -1f, showBody);
            visual.Highlight.Visible = false;
            visual.Tendril.Visible = false;
        }
        else
        {
            visual.Mate.Visible = false;
            visual.Body.Width = DanmakuVineShamblerGraspingVinesConstants.BodyWidthPx;
            visual.Glow.Width = DanmakuVineShamblerGraspingVinesConstants.GlowWidthPx;
            ApplyLine(visual.Body, runtime.Drawn, runtime.DrawnCount, showBody);
            ApplyOffsetLine(visual.Highlight, runtime, -1.7f, showBody);
            ApplyTendril(visual.Tendril, runtime, showBody && growth > 0.08f);
        }

        var flash = StrikeFlash(runtime);
        var shade = runtime.Shade;
        var body = DanmakuVineShamblerGraspingVinesConstants.BodyColor
            .Lerp(DanmakuVineShamblerGraspingVinesConstants.FlashColor, flash * 0.7f);
        var bodyColor = new Color(
            Mathf.Clamp(body.R * shade, 0f, 1f),
            Mathf.Clamp(body.G * shade, 0f, 1f),
            Mathf.Clamp(body.B * shade, 0f, 1f),
            1f);
        visual.Body.DefaultColor = bodyColor;
        visual.Mate.DefaultColor = bodyColor.Lerp(DanmakuVineShamblerGraspingVinesConstants.ShadowColor, 0.35f);
        visual.Glow.DefaultColor = DanmakuVineShamblerGraspingVinesConstants.GlowColor with
        {
            A = DanmakuVineShamblerGraspingVinesConstants.GlowColor.A * (0.85f + flash * 0.4f),
        };
        if (runtime.SnakeSkin)
        {
            var lit = DanmakuSnakeSkin.Body.Lerp(DanmakuSnakeSkin.Flash, flash * 0.65f);
            visual.Body.DefaultColor = ScaleRgb(lit, shade);
            visual.Mate.DefaultColor = ScaleRgb(
                DanmakuSnakeSkin.Mate.Lerp(DanmakuSnakeSkin.Flash, flash * 0.25f),
                shade);
            visual.Glow.DefaultColor = DanmakuSnakeSkin.Glow with
            {
                A = DanmakuSnakeSkin.Glow.A * (0.85f + flash * 0.45f),
            };
            visual.Shadow.DefaultColor = DanmakuSnakeSkin.Shadow;
            visual.Telegraph.DefaultColor = Colors.White;
            visual.Telegraph.Width = 4.2f;
            PaintSnakeScales(visual.Body);
            PaintSnakeScales(visual.Mate);
        }

        var vineAlpha = VineAlpha(runtime);
        var vineMod = new Color(1f, 1f, 1f, vineAlpha);
        visual.Glow.Modulate = vineMod;
        visual.Shadow.Modulate = vineMod;
        visual.Body.Modulate = vineMod;
        visual.Highlight.Modulate = vineMod;
        visual.Tendril.Modulate = vineMod;
        visual.Mate.Modulate = vineMod;

        if (runtime.ChaseSoul && runtime.Phase == DanmakuGraspingVinePhase.Telegraph)
            visual.Telegraph.Points = (Vector2[])runtime.Base.Clone();

        var teleAlpha = TelegraphAlpha(runtime);
        visual.Telegraph.Visible = teleAlpha > 0.02f;
        visual.Telegraph.Modulate = (runtime.SnakeSkin
                ? DanmakuSnakeSkin.Telegraph
                : DanmakuVineShamblerGraspingVinesConstants.TelegraphColor)
            with { A = teleAlpha };

        SyncBud(visual, runtime, growth, vineAlpha);
        SyncOrnaments(visual, runtime, growth, vineAlpha);
    }

    internal static bool TouchesSoul(DanmakuBullet bullet, Rect2 soulHitbox) =>
        Touches(bullet, soulHitbox, graze: false);

    internal static bool TouchesGraze(DanmakuBullet bullet, Rect2 mask) =>
        Touches(bullet, mask, graze: true);

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        if (!IsHot(bullet) || bullet.GraspingVinesRuntime is not { DrawnCount: >= 2 } runtime)
            return new Rect2(Offscreen, Vector2.Zero);

        var tip = runtime.DrawnCount - 1;
        var start = Math.Max(0, tip - 1);
        return SegmentAabb(runtime.Drawn[start], runtime.Drawn[tip], DanmakuVineShamblerGraspingVinesConstants.HitTipPx);
    }

    internal static void CollectDebugHitboxes(DanmakuBullet bullet, Action<Rect2> add)
    {
        if (!IsHot(bullet) || bullet.GraspingVinesRuntime is not { } runtime)
            return;

        ForEachSegment(runtime, DanmakuVineShamblerGraspingVinesConstants.HitRootPx, DanmakuVineShamblerGraspingVinesConstants.HitTipPx,
            (a, b, thickness) => add(SegmentAabb(a, b, thickness)));
    }

    private static bool Touches(DanmakuBullet bullet, Rect2 target, bool graze)
    {
        if (!IsHot(bullet) || bullet.GraspingVinesRuntime is not { } runtime)
            return false;

        var root = graze
            ? DanmakuVineShamblerGraspingVinesConstants.GrazeRootPx
            : DanmakuVineShamblerGraspingVinesConstants.HitRootPx;
        var tip = graze
            ? DanmakuVineShamblerGraspingVinesConstants.GrazeTipPx
            : DanmakuVineShamblerGraspingVinesConstants.HitTipPx;
        var blocked = false;

        var hit = false;
        ForEachSegment(runtime, root, tip, (a, b, thickness) =>
        {
            if (hit)
                return;

            if (!SegmentHits(a, b, thickness, target))
                return;

            // 用藤段中点的小方块问护盾，避免斜段外接矩形把旁边的盾也算成挡住。
            var mid = (a + b) * 0.5f;
            var pad = new Vector2(thickness, thickness);
            if (!graze && DanmakuGreenSoulGameplay.ShieldCovers(new Rect2(mid - pad * 0.5f, pad)))
            {
                blocked = true;
                return;
            }

            hit = true;
        });

        if (!graze && blocked && !hit && !runtime.ShieldBlockRewarded)
        {
            runtime.ShieldBlockRewarded = true;
            DanmakuGreenSoulGameplay.NotifyShieldBlock(bullet.GrazePoints);
        }

        return hit;
    }

    private static void ForEachSegment(
        DanmakuVineShamblerGraspingVinesRuntime runtime,
        float rootThickness,
        float tipThickness,
        Action<Vector2, Vector2, float> visit)
    {
        var count = runtime.DrawnCount;
        if (count < 2)
            return;

        for (var i = 0; i < count - 1; i++)
        {
            var u = (i + 0.5f) / (count - 1);
            var thickness = Mathf.Lerp(rootThickness, tipThickness, u);
            visit(runtime.Drawn[i], runtime.Drawn[i + 1], thickness);
        }
    }

    private static bool SegmentHits(Vector2 a, Vector2 b, float thickness, Rect2 target)
    {
        var delta = b - a;
        var length = delta.Length();
        if (length < 0.4f)
            return new Rect2(a - new Vector2(thickness, thickness) * 0.5f, new Vector2(thickness, thickness)).Intersects(target);

        var center = (a + b) * 0.5f;
        var angle = Mathf.Atan2(delta.Y, delta.X);
        return DanmakuRotatedHitbox.IntersectsAabb(center, new Vector2(length, thickness), angle, target);
    }

    private static Rect2 SegmentAabb(Vector2 a, Vector2 b, float thickness)
    {
        var delta = b - a;
        var length = Mathf.Max(delta.Length(), 0.4f);
        var center = (a + b) * 0.5f;
        var angle = Mathf.Atan2(delta.Y, delta.X);
        return DanmakuRotatedHitbox.GetEnclosingAabb(center, new Vector2(length, thickness), angle);
    }

    private static void Enter(DanmakuVineShamblerGraspingVinesRuntime runtime, DanmakuGraspingVinePhase phase)
    {
        runtime.Phase = phase;
        runtime.PhaseElapsed = 0f;
    }

    private static void RebuildDrawn(DanmakuVineShamblerGraspingVinesRuntime runtime)
    {
        var growth = Growth01(runtime);
        var swayScale = SwayScale(runtime, growth);
        var samples = DanmakuVineShamblerGraspingVinesConstants.SpineSamples;
        if (growth <= 0.001f || samples < 2)
        {
            runtime.DrawnCount = 0;
            return;
        }

        var last = samples - 1;
        var scaled = growth * last;
        var whole = Mathf.Clamp(Mathf.FloorToInt(scaled + 0.0001f), 0, last);
        var frac = Mathf.Clamp(scaled - whole, 0f, 1f);
        var count = 0;

        for (var i = 0; i <= whole && i < samples; i++)
            runtime.Drawn[count++] = Swayed(runtime, i, swayScale);

        if (whole < last && frac > 0.02f)
        {
            var a = Swayed(runtime, whole, swayScale);
            var b = Swayed(runtime, whole + 1, swayScale);
            runtime.Drawn[count++] = a.Lerp(b, frac);
        }

        runtime.DrawnCount = count;
    }

    private static Vector2 Swayed(DanmakuVineShamblerGraspingVinesRuntime runtime, int index, float swayScale)
    {
        var samples = DanmakuVineShamblerGraspingVinesConstants.SpineSamples;
        var t = index / (float)(samples - 1);
        return runtime.Base[index] + runtime.BaseNormal[index] * SwayOffset(runtime, t, swayScale);
    }

    private static float SwayOffset(DanmakuVineShamblerGraspingVinesRuntime runtime, float t, float swayScale)
    {
        if (swayScale <= 0.001f)
            return 0f;

        var along = Mathf.Pow(Mathf.Clamp(t, 0f, 1f), 1.3f);
        var primary = Mathf.Sin(
            runtime.Time * DanmakuVineShamblerGraspingVinesConstants.SwayHz * Mathf.Tau + runtime.SwayPhase);
        var fine = Mathf.Sin(
            runtime.Time * DanmakuVineShamblerGraspingVinesConstants.SwayFineHz * Mathf.Tau + runtime.SwayPhase * 1.7f);
        return (primary * DanmakuVineShamblerGraspingVinesConstants.SwayAmpPx
                + fine * DanmakuVineShamblerGraspingVinesConstants.SwayFineAmpPx)
            * along
            * swayScale;
    }

    private static float Growth01(DanmakuVineShamblerGraspingVinesRuntime runtime) =>
        runtime.Phase switch
        {
            DanmakuGraspingVinePhase.Grow => EaseOutCubic(
                runtime.PhaseElapsed / runtime.GrowSeconds),
            DanmakuGraspingVinePhase.Hold => 1f,
            DanmakuGraspingVinePhase.Snap => 1f - EaseInCubic(
                runtime.PhaseElapsed / DanmakuVineShamblerGraspingVinesConstants.SnapSeconds),
            _ => 0f,
        };

    private static float SwayScale(DanmakuVineShamblerGraspingVinesRuntime runtime, float growth) =>
        runtime.Phase switch
        {
            DanmakuGraspingVinePhase.Grow => growth * DanmakuVineShamblerGraspingVinesConstants.GrowSwayScale,
            DanmakuGraspingVinePhase.Hold => 1f,
            DanmakuGraspingVinePhase.Snap => growth,
            _ => 0f,
        };

    private static float VineAlpha(DanmakuVineShamblerGraspingVinesRuntime runtime) =>
        runtime.Phase switch
        {
            DanmakuGraspingVinePhase.Snap => 1f - EaseInCubic(
                runtime.PhaseElapsed / DanmakuVineShamblerGraspingVinesConstants.SnapSeconds),
            DanmakuGraspingVinePhase.Debris => 0f,
            _ => 1f,
        };

    private static float TelegraphAlpha(DanmakuVineShamblerGraspingVinesRuntime runtime)
    {
        var pulse = 0.42f + 0.48f * (0.5f + 0.5f * Mathf.Sin(runtime.Time * 26f));
        return runtime.Phase switch
        {
            DanmakuGraspingVinePhase.Telegraph => pulse,
            DanmakuGraspingVinePhase.Grow => pulse * (1f - Mathf.Clamp(Growth01(runtime) / 0.42f, 0f, 1f)),
            _ => 0f,
        };
    }

    private static float StrikeFlash(DanmakuVineShamblerGraspingVinesRuntime runtime) =>
        runtime.Phase switch
        {
            DanmakuGraspingVinePhase.Grow => Mathf.Clamp(
                1f - runtime.PhaseElapsed / DanmakuVineShamblerGraspingVinesConstants.StrikeFlashSeconds,
                0f,
                1f),
            DanmakuGraspingVinePhase.Snap => Mathf.Clamp(
                1f - runtime.PhaseElapsed / DanmakuVineShamblerGraspingVinesConstants.SnapFlashSeconds,
                0f,
                1f),
            _ => 0f,
        };

    /// <summary>预瞄和伸出时把藤尖跟到灵魂稍前一点。停留之后锁住，给躲的窗口。</summary>
    private static void FollowSoul(DanmakuVineShamblerGraspingVinesRuntime runtime)
    {
        if (!runtime.ChaseSoul
            || runtime.Phase is not (DanmakuGraspingVinePhase.Telegraph or DanmakuGraspingVinePhase.Grow))
            return;

        var sinceTelegraph = runtime.Phase == DanmakuGraspingVinePhase.Telegraph
            ? runtime.PhaseElapsed
            : runtime.TelegraphSeconds + runtime.PhaseElapsed;
        if (sinceTelegraph >= runtime.ChaseLockAfterSeconds)
            return;

        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var soul = runtime.ChaseTarget;
        if (soul == null || !GodotObject.IsInstanceValid(soul.Node))
            soul = arena.LocalSoul;
        if (soul == null || !GodotObject.IsInstanceValid(soul.Node))
            return;

        var bounds = arena.BulletCoordinateBounds;
        var target = runtime.ChaseLead ? LeadAim(bounds, soul) : ClampToPlayfield(soul.GetTrailSampleCenter(), bounds);
        var aim = LimitReach(runtime, EnsureReach(bounds, runtime.Anchor, runtime.Inward, target));
        runtime.Aim = aim;
        BuildControls(runtime.Anchor, aim, runtime.Inward, runtime.Bulge, out var controlA, out var controlB);
        runtime.ControlA = controlA;
        runtime.ControlB = controlB;
        FillBase(runtime);
    }

    /// <summary>瞄灵魂稍前一点。跑得太快时截住，避免一帧甩到框对面。</summary>
    internal static Vector2 LeadAim(Rect2 bounds, DanmakuSoul? soul)
    {
        if (soul == null || !GodotObject.IsInstanceValid(soul.Node))
            return bounds.GetCenter();

        var now = soul.GetTrailSampleCenter();
        var ahead = soul.GetTrailSampleCenterAhead(DanmakuVineShamblerGraspingVinesConstants.AimLeadSeconds);
        var lead = ahead - now;
        var max = DanmakuVineShamblerGraspingVinesConstants.MaxLeadPx;
        if (lead.LengthSquared() > max * max && lead.LengthSquared() > 0.0001f)
            ahead = now + lead / lead.Length() * max;

        var margin = DanmakuVineShamblerGraspingVinesConstants.AimMarginPx;
        return new Vector2(
            Mathf.Clamp(ahead.X, bounds.Position.X + margin, bounds.End.X - margin),
            Mathf.Clamp(ahead.Y, bounds.Position.Y + margin, bounds.End.Y - margin));
    }

    private static void FillBase(DanmakuVineShamblerGraspingVinesRuntime runtime)
    {
        var samples = DanmakuVineShamblerGraspingVinesConstants.SpineSamples;
        for (var i = 0; i < samples; i++)
        {
            var t = i / (float)(samples - 1);
            var pose = Evaluate(runtime, t);
            runtime.Base[i] = pose.Point;
            runtime.BaseNormal[i] = pose.Normal;
        }
    }

    private readonly struct VinePose(Vector2 point, Vector2 normal)
    {
        internal Vector2 Point { get; } = point;

        internal Vector2 Normal { get; } = normal;
    }

    private static VinePose Evaluate(DanmakuVineShamblerGraspingVinesRuntime runtime, float t)
    {
        var point = Cubic(runtime.Anchor, runtime.ControlA, runtime.ControlB, runtime.Aim, t);
        var tangent = CubicTangent(runtime.Anchor, runtime.ControlA, runtime.ControlB, runtime.Aim, t);
        var length = tangent.Length();
        var normal = length > 0.001f
            ? new Vector2(-tangent.Y, tangent.X) / length
            : new Vector2(-runtime.Inward.Y, runtime.Inward.X);

        var wobble = Mathf.Sin(t * DanmakuVineShamblerGraspingVinesConstants.WobbleTurns * Mathf.Tau + runtime.WobblePhase)
            * DanmakuVineShamblerGraspingVinesConstants.WobbleAmpPx * t;
        var fine = Mathf.Sin(t * DanmakuVineShamblerGraspingVinesConstants.WobbleFineTurns * Mathf.Tau + runtime.WobblePhase * 1.6f)
            * DanmakuVineShamblerGraspingVinesConstants.WobbleFineAmpPx * t;
        var hook = Mathf.SmoothStep(DanmakuVineShamblerGraspingVinesConstants.HookStartT, 1f, t)
            * DanmakuVineShamblerGraspingVinesConstants.TipHookPx
            * runtime.HookSign;
        return new VinePose(point + normal * (wobble + fine + hook), normal);
    }

    private static Vector2 Cubic(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t)
    {
        var u = 1f - t;
        return u * u * u * a
            + 3f * u * u * t * b
            + 3f * u * t * t * c
            + t * t * t * d;
    }

    private static Vector2 CubicTangent(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t)
    {
        var u = 1f - t;
        return 3f * u * u * (b - a)
            + 6f * u * t * (c - b)
            + 3f * t * t * (d - c);
    }

    private static void BuildControls(
        Vector2 anchor,
        Vector2 aim,
        Vector2 inward,
        float bulge,
        out Vector2 controlA,
        out Vector2 controlB)
    {
        var span = aim - anchor;
        var length = span.Length();
        var dir = length > 1f ? span / length : inward;
        var bow = new Vector2(-dir.Y, dir.X) * bulge;
        controlA = anchor + inward * length * 0.28f + bow * 0.42f;
        controlB = anchor + dir * length * 0.7f + bow;
    }

    private static Vector2 AnchorOnPolygon(IReadOnlyList<Vector2> polygon, DanmakuVineSide side, float along, Random rng)
    {
        var jitter = ((float)rng.NextDouble() - 0.5f) * DanmakuVineShamblerGraspingVinesConstants.AlongJitter;
        var u = Mathf.Clamp(
            along + jitter,
            DanmakuVineShamblerGraspingVinesConstants.AlongMin,
            DanmakuVineShamblerGraspingVinesConstants.AlongMax);
        var bounds = DanmakuVineShamblerChompGeometry.BoundsOf(polygon);
        var outside = DanmakuVineShamblerGraspingVinesConstants.AnchorOutsidePx;
        var inward = Inward(side);
        var edge = side switch
        {
            DanmakuVineSide.Left => HorizontalExtreme(
                polygon,
                Mathf.Lerp(bounds.Position.Y, bounds.End.Y, u),
                min: true),
            DanmakuVineSide.Right => HorizontalExtreme(
                polygon,
                Mathf.Lerp(bounds.Position.Y, bounds.End.Y, u),
                min: false),
            DanmakuVineSide.Top => VerticalExtreme(
                polygon,
                Mathf.Lerp(bounds.Position.X, bounds.End.X, u),
                min: true),
            _ => VerticalExtreme(
                polygon,
                Mathf.Lerp(bounds.Position.X, bounds.End.X, u),
                min: false),
        };
        return edge - inward * outside;
    }

    private static Vector2 HorizontalExtreme(IReadOnlyList<Vector2> polygon, float y, bool min)
    {
        var best = min ? float.MaxValue : float.MinValue;
        var found = false;
        for (var i = 0; i < polygon.Count; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Count];
            var span = b.Y - a.Y;
            if (Mathf.Abs(span) < 0.001f)
                continue;

            var t = (y - a.Y) / span;
            if (t < 0f || t > 1f)
                continue;

            var x = Mathf.Lerp(a.X, b.X, t);
            if (min ? x >= best : x <= best)
                continue;

            best = x;
            found = true;
        }

        if (found)
            return new Vector2(best, y);

        return NearestSideVertex(polygon, y, horizontal: true, min);
    }

    private static Vector2 VerticalExtreme(IReadOnlyList<Vector2> polygon, float x, bool min)
    {
        var best = min ? float.MaxValue : float.MinValue;
        var found = false;
        for (var i = 0; i < polygon.Count; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Count];
            var span = b.X - a.X;
            if (Mathf.Abs(span) < 0.001f)
                continue;

            var t = (x - a.X) / span;
            if (t < 0f || t > 1f)
                continue;

            var y = Mathf.Lerp(a.Y, b.Y, t);
            if (min ? y >= best : y <= best)
                continue;

            best = y;
            found = true;
        }

        if (found)
            return new Vector2(x, best);

        return NearestSideVertex(polygon, x, horizontal: false, min);
    }

    private static Vector2 NearestSideVertex(IReadOnlyList<Vector2> polygon, float axis, bool horizontal, bool min)
    {
        var nearest = polygon[0];
        var nearestScore = float.MaxValue;
        for (var i = 0; i < polygon.Count; i++)
        {
            var point = polygon[i];
            var along = horizontal ? point.Y : point.X;
            var across = horizontal ? point.X : point.Y;
            var score = Mathf.Abs(along - axis) * 8f + (min ? across : -across);
            if (score >= nearestScore)
                continue;

            nearestScore = score;
            nearest = point;
        }

        return nearest;
    }

    private static Vector2 Anchor(Rect2 bounds, DanmakuVineSide side, float along, Random rng)
    {
        var jitter = ((float)rng.NextDouble() - 0.5f) * DanmakuVineShamblerGraspingVinesConstants.AlongJitter;
        var u = Mathf.Clamp(
            along + jitter,
            DanmakuVineShamblerGraspingVinesConstants.AlongMin,
            DanmakuVineShamblerGraspingVinesConstants.AlongMax);
        var x = Mathf.Lerp(bounds.Position.X, bounds.End.X, u);
        var y = Mathf.Lerp(bounds.Position.Y, bounds.End.Y, u);
        var outside = DanmakuVineShamblerGraspingVinesConstants.AnchorOutsidePx;
        return side switch
        {
            DanmakuVineSide.Left => new Vector2(bounds.Position.X - outside, y),
            DanmakuVineSide.Right => new Vector2(bounds.End.X + outside, y),
            DanmakuVineSide.Top => new Vector2(x, bounds.Position.Y - outside),
            _ => new Vector2(x, bounds.End.Y + outside),
        };
    }

    private static Vector2 EnsureReach(Rect2 bounds, Vector2 anchor, Vector2 inward, Vector2 aim)
    {
        aim = ClampToPlayfield(aim, bounds);
        var along = (aim - anchor).Dot(inward);
        var min = DanmakuVineShamblerGraspingVinesConstants.MinReachPx;
        if (along < min)
            aim += inward * (min - along);

        return ClampToPlayfield(aim, bounds);
    }

    private static Vector2 ClampToPlayfield(Vector2 point, Rect2 bounds)
    {
        var margin = DanmakuVineShamblerGraspingVinesConstants.AimMarginPx;
        return new Vector2(
            Mathf.Clamp(point.X, bounds.Position.X + margin, bounds.End.X - margin),
            Mathf.Clamp(point.Y, bounds.Position.Y + margin, bounds.End.Y - margin));
    }

    private static Vector2 Inward(DanmakuVineSide side) =>
        side switch
        {
            DanmakuVineSide.Left => Vector2.Right,
            DanmakuVineSide.Right => Vector2.Left,
            DanmakuVineSide.Top => Vector2.Down,
            _ => Vector2.Up,
        };

    private static void ApplyLine(Line2D line, Vector2[] points, int count, bool visible)
    {
        line.Visible = visible;
        if (!visible || count < 2)
            return;

        var copy = new Vector2[count];
        Array.Copy(points, copy, count);
        line.Points = copy;
    }

    private static void ApplyOffsetLine(
        Line2D line,
        DanmakuVineShamblerGraspingVinesRuntime runtime,
        float distance,
        bool visible)
    {
        var count = runtime.DrawnCount;
        line.Visible = visible && count >= 2;
        if (!line.Visible)
            return;

        var copy = new Vector2[count];
        for (var i = 0; i < count; i++)
        {
            var prev = runtime.Drawn[Math.Max(0, i - 1)];
            var next = runtime.Drawn[Math.Min(count - 1, i + 1)];
            var tangent = next - prev;
            var length = tangent.Length();
            var normal = length > 0.001f ? new Vector2(-tangent.Y, tangent.X) / length : Vector2.Up;
            copy[i] = runtime.Drawn[i] + normal * distance;
        }

        line.Points = copy;
    }

    /// <summary>两股绕着中线拧，符号相反就是麻花的另一股。</summary>
    private static void ApplyBraidStrand(
        Line2D line,
        DanmakuVineShamblerGraspingVinesRuntime runtime,
        float sign,
        bool visible)
    {
        var count = runtime.DrawnCount;
        line.Visible = visible && count >= 2;
        if (!line.Visible)
            return;

        var turns = runtime.SnakeSkin ? 2.6f : 2.2f;
        var amplitude = runtime.SnakeSkin ? 6.5f : 7.5f;
        var spin = runtime.SnakeSkin ? 3.1f : 5.2f;
        var copy = new Vector2[count];
        var last = count - 1;
        for (var i = 0; i < count; i++)
        {
            var prev = runtime.Drawn[Math.Max(0, i - 1)];
            var next = runtime.Drawn[Math.Min(last, i + 1)];
            var tangent = next - prev;
            var length = tangent.Length();
            var normal = length > 0.001f ? new Vector2(-tangent.Y, tangent.X) / length : Vector2.Up;
            var t = i / (float)last;
            var wave = Mathf.Sin(t * turns * Mathf.Tau + runtime.Time * spin) * amplitude * sign;
            copy[i] = runtime.Drawn[i] + normal * wave;
        }

        line.Points = copy;
    }

    private static void ApplyTendril(Line2D line, DanmakuVineShamblerGraspingVinesRuntime runtime, bool visible)
    {
        var limit = DanmakuVineShamblerGraspingVinesConstants.TendrilLength * Growth01(runtime);
        var samples = DanmakuVineShamblerGraspingVinesConstants.SpineSamples;
        if (!visible || limit <= 0.04f)
        {
            line.Visible = false;
            return;
        }

        var last = samples - 1;
        var scaled = limit * last;
        var whole = Mathf.Clamp(Mathf.FloorToInt(scaled), 0, last);
        var count = whole + 1;
        if (count < 2)
        {
            line.Visible = false;
            return;
        }

        var swayScale = SwayScale(runtime, Growth01(runtime));
        var copy = new Vector2[count];
        for (var i = 0; i < count; i++)
        {
            var t = i / (float)last;
            var wave = Mathf.Sin(t * Mathf.Pi) * DanmakuVineShamblerGraspingVinesConstants.TendrilOffsetPx;
            copy[i] = Swayed(runtime, i, swayScale) + runtime.BaseNormal[i] * wave * runtime.HookSign;
        }

        line.Visible = true;
        line.Points = copy;
    }

    private static void SyncBud(VineVisual visual, DanmakuVineShamblerGraspingVinesRuntime runtime, float growth, float vineAlpha)
    {
        Vector2 at;
        float scale;
        float alpha;
        if (runtime.Phase == DanmakuGraspingVinePhase.Telegraph)
        {
            at = runtime.Anchor;
            scale = 0.72f + 0.38f * (0.5f + 0.5f * Mathf.Sin(runtime.Time * 28f));
            alpha = 0.75f + 0.25f * (0.5f + 0.5f * Mathf.Sin(runtime.Time * 28f));
        }
        else if (runtime.DrawnCount >= 1 && runtime.Phase is not DanmakuGraspingVinePhase.Debris)
        {
            at = runtime.Drawn[runtime.DrawnCount - 1];
            var breathe = runtime.Phase == DanmakuGraspingVinePhase.Hold
                ? 1f + 0.07f * Mathf.Sin(runtime.Time * 3.4f + runtime.SwayPhase)
                : 1f;
            scale = breathe * Mathf.Lerp(0.7f, 1f, Mathf.Clamp(growth * 1.4f, 0f, 1f));
            alpha = vineAlpha;
        }
        else
        {
            visual.Bud.Visible = false;
            visual.BudCore.Visible = false;
            return;
        }

        visual.Bud.Visible = alpha > 0.02f;
        visual.BudCore.Visible = visual.Bud.Visible;
        visual.Bud.Position = at;
        visual.BudCore.Position = at;
        var budScale = runtime.SnakeSkin ? scale * 0.68f : scale;
        visual.Bud.Scale = new Vector2(budScale, budScale);
        visual.BudCore.Scale = new Vector2(budScale, budScale);
        visual.Bud.Modulate = new Color(1f, 1f, 1f, alpha);
        visual.BudCore.Modulate = new Color(1f, 1f, 1f, alpha);
        if (runtime.SnakeSkin)
        {
            visual.Bud.Color = DanmakuSnakeSkin.Bud;
            visual.BudCore.Color = DanmakuSnakeSkin.BudCore;
        }
    }

    private static void SyncOrnaments(
        VineVisual visual,
        DanmakuVineShamblerGraspingVinesRuntime runtime,
        float growth,
        float vineAlpha)
    {
        if (runtime.SnakeSkin)
        {
            for (var i = 0; i < visual.Leaves.Length; i++)
                visual.Leaves[i].Visible = false;
            for (var i = 0; i < visual.Knots.Length; i++)
                visual.Knots[i].Visible = false;
            return;
        }

        var alive = runtime.Phase is DanmakuGraspingVinePhase.Grow or DanmakuGraspingVinePhase.Hold or DanmakuGraspingVinePhase.Snap;
        for (var i = 0; i < visual.Leaves.Length; i++)
        {
            var t = DanmakuVineShamblerGraspingVinesConstants.LeafTs[i];
            var show = alive && growth >= t && vineAlpha > 0.05f;
            visual.Leaves[i].Visible = show;
            if (!show)
                continue;

            PlaceAlong(runtime, t, out var point, out var tangent);
            visual.Leaves[i].Position = point;
            visual.Leaves[i].Rotation = Mathf.Atan2(tangent.Y, tangent.X) + visual.LeafBias[i];
            visual.Leaves[i].Modulate = new Color(1f, 1f, 1f, vineAlpha);
        }

        for (var i = 0; i < visual.Knots.Length; i++)
        {
            var t = DanmakuVineShamblerGraspingVinesConstants.KnotTs[i];
            var show = alive && growth >= t && vineAlpha > 0.05f;
            visual.Knots[i].Visible = show;
            if (!show)
                continue;

            PlaceAlong(runtime, t, out var point, out _);
            visual.Knots[i].Position = point;
            visual.Knots[i].Modulate = new Color(1f, 1f, 1f, vineAlpha);
        }
    }

    private static void PlaceAlong(
        DanmakuVineShamblerGraspingVinesRuntime runtime,
        float t,
        out Vector2 point,
        out Vector2 tangent)
    {
        var samples = DanmakuVineShamblerGraspingVinesConstants.SpineSamples;
        var scaled = Mathf.Clamp(t, 0f, 1f) * (samples - 1);
        var index = Mathf.Clamp(Mathf.FloorToInt(scaled), 0, samples - 2);
        var frac = scaled - index;
        var sway = SwayScale(runtime, Growth01(runtime));
        var a = Swayed(runtime, index, sway);
        var b = Swayed(runtime, index + 1, sway);
        point = a.Lerp(b, frac);
        tangent = b - a;
        if (tangent.LengthSquared() < 0.0001f)
            tangent = runtime.Inward;
    }

    private static void SpawnDebris(DanmakuVineShamblerGraspingVinesRuntime runtime)
    {
        var visual = runtime.Visual;
        if (visual == null || runtime.Debris.Count > 0 || runtime.DrawnCount < 2)
            return;

        var rng = Random.Shared;
        var count = DanmakuVineShamblerGraspingVinesConstants.DebrisCount;
        var life = DanmakuVineShamblerGraspingVinesConstants.SnapSeconds
            + DanmakuVineShamblerGraspingVinesConstants.DebrisSeconds;
        for (var i = 0; i < count; i++)
        {
            var u = (i + 0.5f) / count;
            var index = Mathf.Clamp(Mathf.RoundToInt(u * (runtime.DrawnCount - 1)), 0, runtime.DrawnCount - 1);
            var at = runtime.Drawn[index];
            var normal = index < runtime.BaseNormal.Length
                ? runtime.BaseNormal[Mathf.Min(index, runtime.BaseNormal.Length - 1)]
                : runtime.Inward;
            var side = (i % 2 == 0 ? 1f : -1f) * runtime.HookSign;
            var speed = 70f + (float)rng.NextDouble() * 150f;
            var velocity = normal * side * speed + runtime.Inward * (-30f - (float)rng.NextDouble() * 80f);
            velocity += new Vector2(((float)rng.NextDouble() - 0.5f) * 80f, -40f - (float)rng.NextDouble() * 70f);

            var leaf = i % 3 != 2;
            var scale = Mathf.Lerp(0.55f, 1.25f, (float)rng.NextDouble());
            var debrisColor = runtime.SnakeSkin
                ? (leaf ? DanmakuSnakeSkin.Debris : DanmakuSnakeSkin.DebrisDark)
                : (leaf
                    ? DanmakuVineShamblerGraspingVinesConstants.DebrisLeafColor
                    : DanmakuVineShamblerGraspingVinesConstants.DebrisSplinterColor);
            var poly = new Polygon2D
            {
                Name = $"Debris{i}",
                Color = debrisColor,
                Polygon = runtime.SnakeSkin ? ScaleChipShape : (leaf ? LeafShape : SplinterShape),
                Position = at,
                Rotation = (float)rng.NextDouble() * Mathf.Tau,
                Scale = Vector2.One * scale,
                ZIndex = 3,
            };
            visual.Root.AddChildSafely(poly);
            runtime.Debris.Add(new VineDebrisBit
            {
                Node = poly,
                Position = at,
                Velocity = velocity,
                Spin = ((float)rng.NextDouble() - 0.5f) * 10f,
                Life = life,
                Scale = scale,
            });
        }
    }

    private static void TickDebris(DanmakuVineShamblerGraspingVinesRuntime runtime, float delta)
    {
        if (runtime.Debris.Count == 0)
            return;

        var gravity = DanmakuVineShamblerGraspingVinesConstants.DebrisGravity;
        var drag = DanmakuVineShamblerGraspingVinesConstants.DebrisDrag;
        foreach (var bit in runtime.Debris)
        {
            if (!GodotObject.IsInstanceValid(bit.Node))
                continue;

            bit.Age += delta;
            bit.Velocity += new Vector2(0f, gravity) * delta;
            bit.Velocity -= bit.Velocity * drag * delta;
            bit.Position += bit.Velocity * delta;
            bit.Node.Position = bit.Position;
            bit.Node.Rotation += bit.Spin * delta;
            var fade = 1f - Mathf.Clamp(bit.Age / Math.Max(0.001f, bit.Life), 0f, 1f);
            fade = fade * fade;
            bit.Node.Modulate = new Color(1f, 1f, 1f, fade);
            bit.Node.Scale = Vector2.One * bit.Scale * Mathf.Lerp(0.4f, 1f, fade);
        }
    }

    private static float EaseOutCubic(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        return 1f - Mathf.Pow(1f - t, 3f);
    }

    private static float EaseInCubic(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        return t * t * t;
    }

    private static Color ScaleRgb(Color color, float shade) =>
        new(
            Mathf.Clamp(color.R * shade, 0f, 1f),
            Mathf.Clamp(color.G * shade, 0f, 1f),
            Mathf.Clamp(color.B * shade, 0f, 1f),
            color.A);

    private static void PaintSnakeScales(Line2D line)
    {
        var scales = DanmakuSnakeSkin.Scales;
        if (line.Texture == scales)
            return;

        line.Texture = scales;
        line.TextureMode = Line2D.LineTextureMode.Tile;
        line.TextureFilter = CanvasItem.TextureFilterEnum.Linear;
        line.TextureRepeat = CanvasItem.TextureRepeatEnum.Enabled;
    }

    private static Curve TaperCurve()
    {
        if (_taper != null && GodotObject.IsInstanceValid(_taper))
            return _taper;

        var curve = new Curve();
        curve.AddPoint(new Vector2(0f, 1f), 0f, -0.04f);
        curve.AddPoint(new Vector2(0.58f, 0.92f), -0.08f, -0.28f);
        curve.AddPoint(new Vector2(0.86f, 0.46f), -0.85f, -1.05f);
        curve.AddPoint(new Vector2(1f, DanmakuVineShamblerGraspingVinesConstants.TipWidthFactor), -0.3f, 0f);
        _taper = curve;
        return curve;
    }

    private static Line2D MakeLine(string name, float width, Color color, bool tapered, int z)
    {
        var line = new Line2D
        {
            Name = name,
            Width = width,
            DefaultColor = color,
            JointMode = Line2D.LineJointMode.Round,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
            Antialiased = true,
            ZIndex = z,
        };
        if (tapered)
            line.WidthCurve = TaperCurve();
        return line;
    }

    private static Polygon2D MakeDisc(string name, float radius, Color color, int n, int z)
    {
        var points = new Vector2[n];
        for (var i = 0; i < n; i++)
        {
            var angle = i / (float)n * Mathf.Tau;
            points[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }

        return new Polygon2D
        {
            Name = name,
            Color = color,
            Polygon = points,
            ZIndex = z,
        };
    }

    internal sealed class VineVisual
    {
        internal Control Root { get; }

        internal Line2D Telegraph { get; }

        internal Line2D Glow { get; }

        internal Line2D Shadow { get; }

        internal Line2D Body { get; }

        internal Line2D Mate { get; }

        internal Line2D Highlight { get; }

        internal Line2D Tendril { get; }

        internal Polygon2D Bud { get; }

        internal Polygon2D BudCore { get; }

        internal Polygon2D[] Leaves { get; }

        internal float[] LeafBias { get; }

        internal Polygon2D[] Knots { get; }

        internal VineVisual(Control root)
        {
            Root = root;
            Telegraph = MakeLine(
                "Telegraph",
                DanmakuVineShamblerGraspingVinesConstants.TelegraphWidthPx,
                DanmakuVineShamblerGraspingVinesConstants.TelegraphColor,
                tapered: false,
                z: 0);
            Glow = MakeLine("Glow", DanmakuVineShamblerGraspingVinesConstants.GlowWidthPx, DanmakuVineShamblerGraspingVinesConstants.GlowColor, true, 1);
            Shadow = MakeLine("Shadow", DanmakuVineShamblerGraspingVinesConstants.ShadowWidthPx, DanmakuVineShamblerGraspingVinesConstants.ShadowColor, true, 1);
            Body = MakeLine("Body", DanmakuVineShamblerGraspingVinesConstants.BodyWidthPx, DanmakuVineShamblerGraspingVinesConstants.BodyColor, true, 2);
            Mate = MakeLine("Mate", DanmakuVineShamblerGraspingVinesConstants.BodyWidthPx, DanmakuVineShamblerGraspingVinesConstants.BodyColor, true, 2);
            Mate.Visible = false;
            Tendril = MakeLine("Tendril", DanmakuVineShamblerGraspingVinesConstants.TendrilWidthPx, DanmakuVineShamblerGraspingVinesConstants.TendrilColor, true, 2);
            Highlight = MakeLine("Highlight", DanmakuVineShamblerGraspingVinesConstants.HighlightWidthPx, DanmakuVineShamblerGraspingVinesConstants.HighlightColor, true, 3);
            Shadow.Position = new Vector2(1.5f, 2f);
            Bud = MakeDisc("Bud", DanmakuVineShamblerGraspingVinesConstants.BudRadiusPx, DanmakuVineShamblerGraspingVinesConstants.BudColor, 12, 4);
            BudCore = MakeDisc("BudCore", DanmakuVineShamblerGraspingVinesConstants.BudCoreRadiusPx, DanmakuVineShamblerGraspingVinesConstants.BudCoreColor, 10, 5);

            var leafCount = DanmakuVineShamblerGraspingVinesConstants.LeafTs.Length;
            Leaves = new Polygon2D[leafCount];
            LeafBias = new float[leafCount];
            for (var i = 0; i < leafCount; i++)
            {
                var bias = (i % 2 == 0 ? 0.85f : -0.85f);
                LeafBias[i] = bias;
                Leaves[i] = new Polygon2D
                {
                    Name = $"Leaf{i}",
                    Color = DanmakuVineShamblerGraspingVinesConstants.LeafColor,
                    Polygon = LeafShape,
                    Visible = false,
                    ZIndex = 4,
                };
                root.AddChildSafely(Leaves[i]);
            }

            var knotCount = DanmakuVineShamblerGraspingVinesConstants.KnotTs.Length;
            Knots = new Polygon2D[knotCount];
            for (var i = 0; i < knotCount; i++)
            {
                Knots[i] = MakeDisc(
                    $"Knot{i}",
                    3.3f,
                    DanmakuVineShamblerGraspingVinesConstants.KnotColor,
                    8,
                    3);
                Knots[i].Visible = false;
                root.AddChildSafely(Knots[i]);
            }

            root.AddChildSafely(Telegraph);
            root.AddChildSafely(Glow);
            root.AddChildSafely(Shadow);
            root.AddChildSafely(Body);
            root.AddChildSafely(Mate);
            root.AddChildSafely(Tendril);
            root.AddChildSafely(Highlight);
            root.AddChildSafely(Bud);
            root.AddChildSafely(BudCore);
        }
    }
}

internal sealed class DanmakuVineShamblerGraspingVinesRuntime
{
    internal Vector2 Anchor { get; set; }

    internal Vector2 ControlA { get; set; }

    internal Vector2 ControlB { get; set; }

    internal Vector2 Aim { get; set; }

    internal Vector2 Inward { get; set; }

    internal float HookSign { get; init; }

    /// <summary>弯出去的有符号幅度。追灵魂时重算控制点要用同一下弯曲。</summary>
    internal float Bulge { get; set; }

    /// <summary>预瞄和伸出时把尖跟到灵魂。紧绕藤蔓不追。</summary>
    internal bool ChaseSoul { get; set; }

    /// <summary>身体画成麻花双股。紧绕藤蔓仍是单股加卷须。</summary>
    internal bool Braid { get; set; }

    /// <summary>碰到灵魂时加上的紧缠层数。0 表示只走原来的伤害。</summary>
    internal int ConstrictOnHit { get; set; }

    /// <summary>红蛇皮。紧绕藤蔓保持绿色，只有蛇行扼杀者打开。</summary>
    internal bool SnakeSkin { get; set; }

    /// <summary>这根藤追的那一个灵魂。空了就追本地灵魂。</summary>
    internal DanmakuSoul? ChaseTarget { get; set; }

    internal float TelegraphSeconds { get; set; } = DanmakuVineShamblerGraspingVinesConstants.TelegraphSeconds;

    internal float GrowSeconds { get; set; } = DanmakuVineShamblerGraspingVinesConstants.GrowSeconds;

    internal float HoldSeconds { get; set; } = DanmakuVineShamblerGraspingVinesConstants.HoldSeconds;

    /// <summary>预瞄开始后过了这么久就锁住，不再追。默认一直追到伸满。</summary>
    internal float ChaseLockAfterSeconds { get; set; } = float.MaxValue;

    /// <summary>追的时候按灵魂跑的方向预判一截。关掉就瞄灵魂此刻的位置。</summary>
    internal bool ChaseLead { get; set; } = true;

    /// <summary>藤尖离根最远这么远。0 表示不限。</summary>
    internal float MaxReachPx { get; set; }

    internal float WobblePhase { get; init; }

    internal float SwayPhase { get; init; }

    internal float Shade { get; init; } = 1f;

    internal DanmakuGraspingVinePhase Phase { get; set; } = DanmakuGraspingVinePhase.Telegraph;

    internal float PhaseElapsed { get; set; }

    internal float Time { get; set; }

    internal bool ShieldBlockRewarded { get; set; }

    internal Vector2[] Base { get; } = new Vector2[DanmakuVineShamblerGraspingVinesConstants.SpineSamples];

    internal Vector2[] BaseNormal { get; } = new Vector2[DanmakuVineShamblerGraspingVinesConstants.SpineSamples];

    internal Vector2[] Drawn { get; } = new Vector2[DanmakuVineShamblerGraspingVinesConstants.SpineSamples + 1];

    internal int DrawnCount { get; set; }

    internal DanmakuVineShamblerGraspingVinesBullet.VineVisual? Visual { get; set; }

    internal List<VineDebrisBit> Debris { get; } = [];
}

internal sealed class VineDebrisBit
{
    internal Polygon2D Node { get; init; } = null!;

    internal Vector2 Position { get; set; }

    internal Vector2 Velocity { get; set; }

    internal float Spin { get; init; }

    internal float Life { get; init; }

    internal float Scale { get; init; } = 1f;

    internal float Age { get; set; }
}
