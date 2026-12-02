using Godot;

namespace BBT_STR.Combat;

/// <summary>墨迹墨点：点阵 / 同心圆 / 对向公转；长枪轨迹溅射后自机狙。</summary>
internal static class DanmakuVantomInkDotBullet
{
    internal const string TypeId = "vantom_ink_dot";

    internal const float GrazePoints = 1f;

    internal const float HitboxScale = 0.68f;

    internal const int LatticeSideCount = 4;

    internal const int StaticInnerCount = 4;

    internal const int StaticOuterCount = 8;

    internal const int OrbitInnerCount = 3;

    internal const int OrbitOuterCount = 7;

    /// <summary>Godot 2D 正角为画面顺时针。内环 0.22 圈/秒。</summary>
    internal const float InnerOrbitRevolutionsPerSec = 0.22f;

    /// <summary>外环逆时针 0.13 圈/秒；与内环对向，相对约 0.35 圈/秒。</summary>
    internal const float OuterOrbitRevolutionsPerSec = 0.13f;

    /// <summary>偏长，才看得出哪一端在指灵魂。</summary>
    internal static readonly Vector2 VisualSize = new(34f, 54f);

    /// <summary>溅射惯性：沿触手伸出方向冲出的距离。</summary>
    internal const float TrailInertiaPx = 52f;

    internal const float TrailInertiaSeconds = 0.28f;

    /// <summary>悬停瞄准、暗示即将射出。</summary>
    internal const float TrailAimSeconds = 0.26f;

    /// <summary>先溅射出的先进入自机狙。</summary>
    internal const float TrailHomingStaggerSeconds = 0.1f;

    /// <summary>跟踪灵魂的滞后；只跟「刚才」的位置。</summary>
    internal const float TrailSoulLagSeconds = 0.16f;

    /// <summary>转向目标角的时间常数；越小越快贴上，仍走最短弧。</summary>
    internal const float TrailTurnLagSeconds = 0.14f;

    internal const float TrailHomeInitialSpeed = 70f;

    internal const float TrailHomeCubicAccel = 430f;

    /// <summary>图集 <c>head_blob_1</c>（竖长墨团）。</summary>
    private static readonly Rect2 BlobRegion = new(457f, 56f, 95f, 153f);

    /// <summary>贴图朝上的一端对准灵魂：<c>dir.Angle() + π/2</c>。</summary>
    private const float AimSpriteUpOffsetRadians = Mathf.Pi * 0.5f;

    private static readonly Color HaloTint = new(1.05f, 0.88f, 1.2f, 0.92f);

    private static readonly Color HaloCoreTint = new(1.25f, 1.12f, 1.45f, 0.62f);

    private static readonly Color RimTint = new(0.82f, 0.74f, 1.05f, 0.55f);

    private static readonly Color SpriteLift = new(1.62f, 1.52f, 1.78f, 1f);
    private static readonly Color ColumnTint = new("533450");

    internal const float HoverBobPx = 2.2f;

    private static Texture2D? _sharedSprite;

    private static CanvasItemMaterial? _additive;

    internal static DanmakuBullet Create(Vector2 center, int slot, int damage, DanmakuSoul? lockedSoul) =>
        Create(center, slot, damage, lockedSoul, orbit: null);

    internal static DanmakuBullet CreateColumnDot(Vector2 center, float segmentHeight, int slot, int damage, DanmakuSoul? lockedSoul)
    {
        var bullet = Create(center, slot, damage, lockedSoul);
        bullet.Indestructible = true;
        // 五颗墨点按高度平分同一条墨墙，保留原来的横向命中宽度。
        bullet.HitboxSize = new Vector2(bullet.HitboxSize.X, segmentHeight);
        return bullet;
    }

    internal static DanmakuBullet CreateOrbiting(DanmakuVantomInkOrbitSpawn spawn, int slot, int damage, DanmakuSoul? lockedSoul) =>
        Create(
            spawn.Point,
            slot,
            damage,
            lockedSoul,
            new DanmakuVantomInkOrbitState
            {
                Center = spawn.OrbitCenter,
                Radius = spawn.Radius,
                AngleRadians = spawn.AngleRadians,
                AngularVelocityRadians = spawn.AngularVelocityRadians,
            });

    private static DanmakuBullet Create(
        Vector2 center,
        int slot,
        int damage,
        DanmakuSoul? lockedSoul,
        DanmakuVantomInkOrbitState? orbit)
    {
        var visualSize = VisualSize;
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = center - visualSize * 0.5f,
            Velocity = Vector2.Zero,
            VisualSize = visualSize,
            HitboxSize = visualSize * HitboxScale,
            TexturePath = DanmakuBulletAssets.VantomAtlas,
            GrazePoints = GrazePoints,
            Indestructible = false,
            Damage = damage,
            VantomInkDotRuntime = new DanmakuVantomInkDotRuntime
            {
                Rest = center,
                Slot = slot,
                LockedSoul = lockedSoul,
                Orbit = orbit,
            },
        };
    }

    /// <summary>
    /// 长枪轨迹墨点：沿锁定 X 均布。默认每半 2 颗（共 4）；<c>d=2</c> 每触手 2 颗（每半 1）。
    /// </summary>
    internal static IReadOnlyList<Vector2> LanceTrailSlots(Rect2 bounds, float lockedX, int count = 4)
    {
        var halfW = VisualSize.X * 0.5f;
        var x = Mathf.Clamp(lockedX, bounds.Position.X + halfW, bounds.End.X - halfW);
        var top = bounds.Position.Y;
        var h = bounds.Size.Y;
        if (count <= 2)
        {
            return
            [
                new Vector2(x, top + h * 0.25f),
                new Vector2(x, top + h * 0.75f),
            ];
        }

        return
        [
            new Vector2(x, top + h * 0.125f),
            new Vector2(x, top + h * 0.375f),
            new Vector2(x, top + h * 0.625f),
            new Vector2(x, top + h * 0.875f),
        ];
    }

    internal static DanmakuBullet CreateLanceTrail(
        Vector2 center,
        int slot,
        int damage,
        bool extendDown,
        int splashIndex,
        DanmakuSoul? lockedSoul,
        Vector2? extendDirection = null)
    {
        var visualSize = VisualSize;
        var direction = extendDirection ?? (extendDown ? Vector2.Down : Vector2.Up);
        var aim = direction.Angle() + AimSpriteUpOffsetRadians;
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = center - visualSize * 0.5f,
            Velocity = Vector2.Zero,
            VisualSize = visualSize,
            HitboxSize = visualSize * HitboxScale,
            TexturePath = DanmakuBulletAssets.VantomAtlas,
            GrazePoints = GrazePoints,
            Indestructible = false,
            Damage = damage,
            RotationRadians = aim,
            VantomInkDotRuntime = new DanmakuVantomInkDotRuntime
            {
                Rest = center,
                Slot = slot,
                LockedSoul = lockedSoul,
                LastAimRadians = aim,
                TrailExtendDirection = direction,
                SplashIndex = splashIndex,
                TrailPhase = DanmakuVantomInkTrailPhase.Inertia,
            },
        };
    }

    internal static bool IsLanceTrail(DanmakuBullet bullet) =>
        bullet.TypeId == TypeId && bullet.VantomInkDotRuntime?.TrailExtendDirection != null;

    internal static Control CreateVisual(DanmakuBullet data)
    {
        var node = new Control
        {
            Name = $"Bullet_{data.TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = data.VisualSize,
            Size = data.VisualSize,
            PivotOffset = data.VisualSize * 0.5f,
            Position = data.Position,
        };

        if (data.Indestructible)
        {
            node.AddChild(new ColorRect
            {
                Name = "ColumnWall",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Color = ColumnTint,
                Position = (data.VisualSize - data.HitboxSize) * 0.5f,
                Size = data.HitboxSize,
                PivotOffset = data.HitboxSize * 0.5f,
            });
        }

        var additive = LoadAdditiveMaterial();
        var haloSize = data.VisualSize * 2.05f;
        if (ResourceLoader.Exists(DanmakuBulletAssets.JaxRoundGlow))
        {
            var glow = GD.Load<Texture2D>(DanmakuBulletAssets.JaxRoundGlow);
            if (glow != null)
            {
                node.AddChild(new TextureRect
                {
                    Name = "Halo",
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    Texture = glow,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.Scale,
                    Size = haloSize,
                    Position = (data.VisualSize - haloSize) * 0.5f,
                    Modulate = HaloTint,
                    Material = additive,
                });
                var coreSize = data.VisualSize * 1.28f;
                node.AddChild(new TextureRect
                {
                    Name = "HaloCore",
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    Texture = glow,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.Scale,
                    Size = coreSize,
                    Position = (data.VisualSize - coreSize) * 0.5f,
                    Modulate = HaloCoreTint,
                    Material = additive,
                });
            }
        }

        var texture = GetSharedSprite();
        if (texture != null)
        {
            var rimSize = data.VisualSize * 1.14f;
            node.AddChild(new TextureRect
            {
                Name = "Rim",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                Size = rimSize,
                Position = (data.VisualSize - rimSize) * 0.5f,
                Modulate = RimTint,
                Material = additive,
            });
            node.AddChild(new TextureRect
            {
                Name = "Sprite",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                Size = data.VisualSize,
                SelfModulate = SpriteLift,
            });
        }

        SyncVisual(node, data);
        return node;
    }

    internal static void TickMotion(DanmakuBullet bullet, float delta)
    {
        var rt = bullet.VantomInkDotRuntime;
        if (rt == null)
            return;

        rt.Elapsed += delta;
        Vector2 center;
        if (rt.TrailExtendDirection is { } direction)
        {
            TickTrail(bullet, rt, direction, delta);
            return;
        }

        if (rt.Orbit is { } orbit)
        {
            orbit.AngleRadians += orbit.AngularVelocityRadians * delta;
            center = orbit.Center + Vector2.FromAngle(orbit.AngleRadians) * orbit.Radius;
            rt.Orbit = orbit;
        }
        else
        {
            var bob = bullet.Indestructible ? 0f : Mathf.Sin(rt.Elapsed * 5.4f + rt.Slot * 0.7f) * HoverBobPx;
            center = rt.Rest + new Vector2(0f, bob);
        }

        bullet.Position = center - bullet.VisualSize * 0.5f;
        bullet.RotationRadians = AimRotationTowardSoul(rt, center);
    }

    internal static bool TickLifetime(DanmakuBullet bullet, Rect2 fieldBounds)
    {
        var rt = bullet.VantomInkDotRuntime;
        if (rt?.TrailExtendDirection == null)
            return false;

        var center = bullet.Position + bullet.VisualSize * 0.5f;
        const float margin = 120f;
        var grown = new Rect2(
            fieldBounds.Position - new Vector2(margin, margin),
            fieldBounds.Size + new Vector2(margin * 2f, margin * 2f));
        if (rt.TrailPhase == DanmakuVantomInkTrailPhase.Home && !grown.HasPoint(center))
            return true;

        return rt.Elapsed > 4.2f;
    }

    private static void TickTrail(DanmakuBullet bullet, DanmakuVantomInkDotRuntime rt, Vector2 extendDirection, float delta)
    {
        UpdateLaggedSoul(rt, delta);
        rt.PhaseElapsed += delta;
        switch (rt.TrailPhase)
        {
            case DanmakuVantomInkTrailPhase.Inertia:
                TickTrailInertia(bullet, rt, extendDirection, delta);
                return;
            case DanmakuVantomInkTrailPhase.Aim:
                TickTrailAim(bullet, rt, extendDirection, delta);
                return;
            default:
                TickTrailHome(bullet, rt, delta);
                return;
        }
    }

    private static void TickTrailInertia(DanmakuBullet bullet, DanmakuVantomInkDotRuntime rt, Vector2 extendDirection, float delta)
    {
        var u = Mathf.Clamp(rt.PhaseElapsed / TrailInertiaSeconds, 0f, 1f);
        var eased = 1f - (1f - u) * (1f - u) * (1f - u);
        var center = rt.Rest + extendDirection * (TrailInertiaPx * eased);
        ApplyTrailPose(bullet, rt, center, extendDirection, delta);
        if (u < 1f)
            return;

        rt.Rest = center;
        rt.TrailPhase = DanmakuVantomInkTrailPhase.Aim;
        rt.PhaseElapsed = 0f;
    }

    private static void TickTrailAim(DanmakuBullet bullet, DanmakuVantomInkDotRuntime rt, Vector2 extendDirection, float delta)
    {
        var bob = Mathf.Sin(rt.PhaseElapsed * 8.2f) * 1.5f;
        var center = rt.Rest + extendDirection * bob;
        var toLagged = rt.LastSoulCenter - center;
        var aimDir = toLagged.LengthSquared() < 16f ? extendDirection : toLagged;
        ApplyTrailPose(bullet, rt, center, aimDir, delta);
        if (rt.PhaseElapsed < TrailAimSeconds + rt.SplashIndex * TrailHomingStaggerSeconds)
            return;

        rt.HomeDir = aimDir.Normalized();
        rt.Rest = center;
        rt.TrailPhase = DanmakuVantomInkTrailPhase.Home;
        rt.PhaseElapsed = 0f;
    }

    private static void TickTrailHome(DanmakuBullet bullet, DanmakuVantomInkDotRuntime rt, float delta)
    {
        var t = rt.PhaseElapsed;
        var travel = TrailHomeInitialSpeed * t + TrailHomeCubicAccel * t * t * t;
        var center = rt.Rest + rt.HomeDir * travel;
        ApplyTrailPose(bullet, rt, center, rt.HomeDir, delta);
    }

    private static void ApplyTrailPose(
        DanmakuBullet bullet,
        DanmakuVantomInkDotRuntime rt,
        Vector2 center,
        Vector2 dir,
        float delta)
    {
        bullet.Position = center - bullet.VisualSize * 0.5f;
        if (dir.LengthSquared() < 0.0001f)
        {
            bullet.RotationRadians = rt.LastAimRadians;
            return;
        }

        var target = dir.Angle() + AimSpriteUpOffsetRadians;
        var blend = delta <= 0f ? 0f : 1f - Mathf.Exp(-delta / TrailTurnLagSeconds);
        rt.LastAimRadians = Mathf.LerpAngle(rt.LastAimRadians, target, blend);
        bullet.RotationRadians = rt.LastAimRadians;
    }

    private static void UpdateLaggedSoul(DanmakuVantomInkDotRuntime rt, float delta)
    {
        var sample = rt.LastSoulCenter;
        var soul = rt.LockedSoul;
        if (soul != null && GodotObject.IsInstanceValid(soul.Node) && soul.ParticipatesInDanmaku)
            sample = soul.GetHitbox().GetCenter();

        if (!rt.LagReady)
        {
            rt.LastSoulCenter = sample;
            rt.LagReady = true;
            return;
        }

        var blend = 1f - Mathf.Exp(-delta / TrailSoulLagSeconds);
        rt.LastSoulCenter = rt.LastSoulCenter.Lerp(sample, blend);
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        node.PivotOffset = data.VisualSize * 0.5f;
        node.Rotation = data.RotationRadians;
        node.Position = data.Position;
        if (data.Indestructible && node.GetNodeOrNull<ColorRect>("ColumnWall") is { } wall)
            wall.Rotation = -node.Rotation;
    }

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        var visualCenter = bullet.Position + bullet.VisualSize * 0.5f;
        return new Rect2(visualCenter - bullet.HitboxSize * 0.5f, bullet.HitboxSize);
    }

    internal static Texture2D? GetSharedSprite()
    {
        if (_sharedSprite != null && GodotObject.IsInstanceValid(_sharedSprite))
            return _sharedSprite;

        if (!ResourceLoader.Exists(DanmakuBulletAssets.VantomAtlas))
            return null;

        var source = GD.Load<Texture2D>(DanmakuBulletAssets.VantomAtlas);
        if (source == null)
            return null;

        _sharedSprite = new AtlasTexture
        {
            Atlas = source,
            Region = BlobRegion,
            FilterClip = true,
        };
        return _sharedSprite;
    }

    private static CanvasItemMaterial LoadAdditiveMaterial()
    {
        if (_additive != null && GodotObject.IsInstanceValid(_additive))
            return _additive;

        if (ResourceLoader.Exists(DanmakuBulletAssets.AdditiveCanvasItem)
            && GD.Load<CanvasItemMaterial>(DanmakuBulletAssets.AdditiveCanvasItem) is { } shared)
        {
            _additive = shared;
            return shared;
        }

        _additive = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        return _additive;
    }

    private static float AimRotationTowardSoul(DanmakuVantomInkDotRuntime rt, Vector2 dotCenter)
    {
        var soul = rt.LockedSoul;
        if (soul != null && GodotObject.IsInstanceValid(soul.Node) && soul.ParticipatesInDanmaku)
            rt.LastSoulCenter = soul.GetHitbox().GetCenter();

        var toSoul = rt.LastSoulCenter - dotCenter;
        if (toSoul.LengthSquared() < 4f)
            return rt.LastAimRadians;

        rt.LastAimRadians = toSoul.Angle() + AimSpriteUpOffsetRadians;
        return rt.LastAimRadians;
    }

    internal static IReadOnlyList<Vector2> SquareLattice(Rect2 bounds, int countOnSide)
    {
        var pad = 56f;
        var origin = bounds.Position + new Vector2(pad, pad);
        var usable = bounds.Size - new Vector2(pad * 2f, pad * 2f);
        var step = countOnSide <= 1 ? Vector2.Zero : usable / (countOnSide - 1);
        var points = new List<Vector2>(countOnSide * countOnSide);
        for (var y = 0; y < countOnSide; y++)
        {
            for (var x = 0; x < countOnSide; x++)
                points.Add(origin + new Vector2(x * step.X, y * step.Y));
        }

        return points;
    }

    internal static IReadOnlyList<Vector2> ConcentricRings(Rect2 bounds)
    {
        var (center, inner, outer) = RingRadii(bounds);
        var points = new List<Vector2>(StaticInnerCount + StaticOuterCount);
        AppendRing(points, center, inner, StaticInnerCount);
        AppendRing(points, center, outer, StaticOuterCount);
        return points;
    }

    internal static IReadOnlyList<DanmakuVantomInkOrbitSpawn> OrbitingRings(Rect2 bounds)
    {
        var (center, inner, outer) = RingRadii(bounds);
        var dots = new List<DanmakuVantomInkOrbitSpawn>(OrbitInnerCount + OrbitOuterCount);
        // Godot 2D 正角 = 画面顺时针。
        var innerOmega = InnerOrbitRevolutionsPerSec * Mathf.Tau;
        var outerOmega = -OuterOrbitRevolutionsPerSec * Mathf.Tau;
        AppendOrbitRing(dots, center, inner, OrbitInnerCount, innerOmega, -Mathf.Pi * 0.5f);
        AppendOrbitRing(dots, center, outer, OrbitOuterCount, outerOmega, -Mathf.Pi * 0.5f + Mathf.Pi / OrbitOuterCount);
        return dots;
    }

    private static (Vector2 Center, float Inner, float Outer) RingRadii(Rect2 bounds)
    {
        var center = bounds.GetCenter();
        var span = Mathf.Min(bounds.Size.X, bounds.Size.Y);
        return (center, span * 0.20f, span * 0.45f);
    }

    private static void AppendRing(List<Vector2> points, Vector2 center, float radius, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var angle = Mathf.Tau * i / count - Mathf.Pi * 0.5f;
            points.Add(center + Vector2.FromAngle(angle) * radius);
        }
    }

    private static void AppendOrbitRing(
        List<DanmakuVantomInkOrbitSpawn> dots,
        Vector2 center,
        float radius,
        int count,
        float angularVelocity,
        float phaseRadians)
    {
        for (var i = 0; i < count; i++)
        {
            var angle = phaseRadians + Mathf.Tau * i / count;
            dots.Add(new DanmakuVantomInkOrbitSpawn
            {
                Point = center + Vector2.FromAngle(angle) * radius,
                OrbitCenter = center,
                Radius = radius,
                AngleRadians = angle,
                AngularVelocityRadians = angularVelocity,
            });
        }
    }
}

internal struct DanmakuVantomInkOrbitState
{
    internal Vector2 Center;

    internal float Radius;

    internal float AngleRadians;

    internal float AngularVelocityRadians;
}

internal readonly struct DanmakuVantomInkOrbitSpawn
{
    internal Vector2 Point { get; init; }

    internal Vector2 OrbitCenter { get; init; }

    internal float Radius { get; init; }

    internal float AngleRadians { get; init; }

    internal float AngularVelocityRadians { get; init; }
}

internal sealed class DanmakuVantomInkDotRuntime
{
    internal Vector2 Rest { get; set; }

    internal int Slot { get; init; }

    internal DanmakuSoul? LockedSoul { get; init; }

    internal DanmakuVantomInkOrbitState? Orbit { get; set; }

    internal float Elapsed { get; set; }

    internal Vector2 LastSoulCenter { get; set; }

    internal float LastAimRadians { get; set; }

    /// <summary>长枪溅射的初始方向；<c>null</c> 为悬停 / 公转墨点。</summary>
    internal Vector2? TrailExtendDirection { get; init; }

    internal int SplashIndex { get; init; }

    internal DanmakuVantomInkTrailPhase TrailPhase { get; set; }

    internal float PhaseElapsed { get; set; }

    internal Vector2 HomeDir { get; set; }

    internal bool LagReady { get; set; }
}

internal enum DanmakuVantomInkTrailPhase
{
    Inertia,
    Aim,
    Home,
}
