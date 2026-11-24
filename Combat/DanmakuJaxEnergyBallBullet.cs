using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// 闪光贾克斯果能量球：沿战斗框内切圆公转；外观复用原版 Cast 投射物（blob / 光晕 / 拖尾）。
/// </summary>
internal static class DanmakuJaxEnergyBallBullet
{
    internal const string TypeId = "jax_energy_ball";

    internal const float GrazePoints = 3f;

    internal const float RevolutionsPerSecond = 1.5f;

    internal const float StartLeftRadians = Mathf.Pi;

    internal const float StartRightRadians = 0f;

    /// <summary>原版 <c>snapping_jaxfruit.tscn</c> Visuals 缩放。</summary>
    internal const float VanillaVisualScale = 0.3f;

    /// <summary>弹场内相对原版投射物再缩小。</summary>
    private const float DanmakuSizeScale = 0.55f;

    /// <summary>原版 BlobParticles <c>scale_min</c>。</summary>
    private const float VanillaBlobScaleMin = 0.85f;

    private const float HitboxScale = 0.8f;

    /// <summary>直线那颗比公转那颗小一圈，一次场上会有好几颗。</summary>
    private const float ShotSizeScale = 0.75f;

    private const float ShotLifeSeconds = 4f;

    private const float SpinDegPerSec = -27.5f;

    private const int TrailMaxPoints = 10;

    private const float TrailWidthPx = 13f;

    private static readonly Vector2 FallbackVisualSize = new(72f, 72f);

    private static readonly Color BlobTint = new(0.49f, 0.2744f, 0.335487f, 1f);

    private static readonly Color GlowTint = new(0.63f, 0.3591f, 0.363615f, 1f);

    private static readonly Color TrailColor = new(0.75f, 0.093625f, 0.0825f, 1f);

    internal static DanmakuBullet Create(
        Rect2 playableBounds,
        float startAngleRadians,
        bool clockwise,
        int damage)
    {
        var visualSize = ResolveVisualSize();
        var orbitCenter = playableBounds.GetCenter();
        var ballRadius = Mathf.Max(visualSize.X, visualSize.Y) * 0.5f;
        var orbitRadius = Mathf.Max(
            8f,
            Mathf.Min(playableBounds.Size.X, playableBounds.Size.Y) * 0.5f - ballRadius);
        var angularVelocity = (clockwise ? 1f : -1f) * RevolutionsPerSecond * Mathf.Tau;
        var center = OrbitPoint(orbitCenter, orbitRadius, startAngleRadians);

        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = center - visualSize * 0.5f,
            Velocity = Vector2.Zero,
            VisualSize = visualSize,
            HitboxSize = visualSize * HitboxScale,
            TexturePath = DanmakuBulletAssets.JaxBlob,
            GrazePoints = GrazePoints,
            Indestructible = true,
            Damage = damage,
            RotationRadians = 0f,
            JaxEnergyBallRuntime = new DanmakuJaxEnergyBallRuntime
            {
                OrbitCenter = orbitCenter,
                OrbitRadius = orbitRadius,
                AngleRadians = startAngleRadians,
                AngularVelocityRadians = angularVelocity,
            },
        };
    }

    /// <summary>直线飞的一颗，外观和公转那颗相同。飞出框外或寿命到了就移除。</summary>
    internal static DanmakuBullet CreateShot(Vector2 center, Vector2 velocity, int damage)
    {
        var visualSize = ResolveVisualSize() * ShotSizeScale;
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = center - visualSize * 0.5f,
            Velocity = Vector2.Zero,
            VisualSize = visualSize,
            HitboxSize = visualSize * HitboxScale,
            TexturePath = DanmakuBulletAssets.JaxBlob,
            GrazePoints = GrazePoints,
            Indestructible = true,
            Damage = damage,
            RotationRadians = 0f,
            JaxEnergyBallRuntime = new DanmakuJaxEnergyBallRuntime
            {
                Straight = true,
                Center = center,
                ShotVelocity = velocity,
                LifeLeft = ShotLifeSeconds,
            },
        };
    }

    internal static void AttachVisual(Control node, DanmakuBullet data)
    {
        var additive = LoadAdditiveMaterial();
        var visualSize = data.VisualSize;
        node.PivotOffset = visualSize * 0.5f;

        if (ResourceLoader.Exists(DanmakuBulletAssets.JaxBlob))
        {
            var blob = GD.Load<Texture2D>(DanmakuBulletAssets.JaxBlob);
            node.AddChildSafely(new TextureRect
            {
                Name = "Core",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = blob,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                Size = visualSize,
                PivotOffset = visualSize * 0.5f,
                Material = additive,
                Modulate = BlobTint,
            });
        }

        var glow = new CpuParticles2D
        {
            Name = "Glow",
            Position = visualSize * 0.5f,
            Amount = 7,
            Lifetime = 1f,
            Preprocess = 1f,
            Emitting = true,
            LocalCoords = true,
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = 54.7f * VanillaVisualScale * DanmakuSizeScale,
            Gravity = Vector2.Zero,
            AngleMin = 0f,
            AngleMax = 360f,
            AngularVelocityMin = -45f,
            AngularVelocityMax = -10f,
            ScaleAmountMin = 0.6f * DanmakuSizeScale,
            ScaleAmountMax = 1.5f * DanmakuSizeScale,
            Color = GlowTint,
            Material = additive,
        };
        if (ResourceLoader.Exists(DanmakuBulletAssets.JaxRoundGlow))
            glow.Texture = GD.Load<Texture2D>(DanmakuBulletAssets.JaxRoundGlow);
        node.AddChildSafely(glow);

        var trail = new Line2D
        {
            Name = "Trail",
            Width = TrailWidthPx * DanmakuSizeScale,
            DefaultColor = TrailColor,
            TextureMode = Line2D.LineTextureMode.Tile,
            JointMode = Line2D.LineJointMode.Round,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
            Material = additive,
            Gradient = CreateTrailGradient(),
            WidthCurve = CreateTrailWidthCurve(),
        };
        if (ResourceLoader.Exists(DanmakuBulletAssets.JaxTrail))
            trail.Texture = GD.Load<Texture2D>(DanmakuBulletAssets.JaxTrail);
        node.AddChildSafely(trail);

        if (data.JaxEnergyBallRuntime != null)
            data.JaxEnergyBallRuntime.Trail = trail;
    }

    /// <summary>返回 true 表示直线那颗已经飞出框或到寿命，可以移除。公转那颗一直留到弹场结束。</summary>
    internal static bool TickMotion(DanmakuBullet bullet, float delta, Rect2 fieldBounds)
    {
        var rt = bullet.JaxEnergyBallRuntime;
        if (rt == null)
            return false;

        rt.SpinRadians += Mathf.DegToRad(SpinDegPerSec) * delta;
        bullet.RotationRadians = rt.SpinRadians;
        if (rt.Straight)
        {
            rt.Center += rt.ShotVelocity * delta;
            rt.LifeLeft -= delta;
            bullet.Position = rt.Center - bullet.VisualSize * 0.5f;
            var margin = Mathf.Max(bullet.VisualSize.X, bullet.VisualSize.Y) + 24f;
            return rt.LifeLeft <= 0f || !fieldBounds.Grow(margin).HasPoint(rt.Center);
        }

        rt.AngleRadians += rt.AngularVelocityRadians * delta;
        var center = OrbitPoint(rt.OrbitCenter, rt.OrbitRadius, rt.AngleRadians);
        bullet.Position = center - bullet.VisualSize * 0.5f;
        return false;
    }

    private static Vector2 CenterOf(DanmakuJaxEnergyBallRuntime rt) =>
        rt.Straight ? rt.Center : OrbitPoint(rt.OrbitCenter, rt.OrbitRadius, rt.AngleRadians);

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        node.PivotOffset = data.VisualSize * 0.5f;
        node.Rotation = 0f;
        node.Position = data.Position;
        if (node.GetNodeOrNull<TextureRect>("Core") is { } core)
            core.Rotation = data.RotationRadians;

        var rt = data.JaxEnergyBallRuntime;
        if (rt != null)
            TickTrail(rt.Trail, CenterOf(rt));
    }

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        var visualCenter = bullet.Position + bullet.VisualSize * 0.5f;
        return new Rect2(visualCenter - bullet.HitboxSize * 0.5f, bullet.HitboxSize);
    }

    internal static Vector2 ResolveVisualSize()
    {
        var path = DanmakuBulletAssets.JaxBlob;
        if (!ResourceLoader.Exists(path))
            return FallbackVisualSize;

        var texture = GD.Load<Texture2D>(path);
        var native = texture?.GetWidth() ?? FallbackVisualSize.X;
        var displayed = native * VanillaBlobScaleMin * VanillaVisualScale * DanmakuSizeScale;
        return new Vector2(displayed, displayed);
    }

    private static void TickTrail(Line2D? trail, Vector2 fieldCenter)
    {
        if (trail == null || !GodotObject.IsInstanceValid(trail))
            return;

        var global = DanmakuCoordBridge.TryBulletFieldToGlobal(fieldCenter);
        if (global is not { } point)
            return;

        trail.GlobalPosition = Vector2.Zero;
        trail.GlobalRotation = 0f;
        trail.GlobalScale = Vector2.One;
        trail.AddPoint(point);
        while (trail.GetPointCount() > TrailMaxPoints)
            trail.RemovePoint(0);
    }

    private static CanvasItemMaterial LoadAdditiveMaterial()
    {
        if (ResourceLoader.Exists(DanmakuBulletAssets.AdditiveCanvasItem)
            && GD.Load<CanvasItemMaterial>(DanmakuBulletAssets.AdditiveCanvasItem) is { } shared)
            return shared;

        return new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }

    private static Gradient CreateTrailGradient()
    {
        var gradient = new Gradient();
        gradient.Offsets = [0f, 0.186f, 0.465f, 1f];
        gradient.Colors =
        [
            new Color(0f, 0f, 0f, 1f),
            new Color(0.0103226f, 0.0024086f, 0f, 1f),
            new Color(0.16f, 0.042f, 0.04f, 1f),
            new Color(0.29f, 0.06757f, 0.0638f, 1f),
        ];
        return gradient;
    }

    private static Curve CreateTrailWidthCurve()
    {
        var curve = new Curve();
        curve.AddPoint(new Vector2(0.00671142f, 0.60473f), 0f, 0.486989f);
        curve.AddPoint(new Vector2(1f, 1f), 0.299151f, 0f);
        return curve;
    }

    private static Vector2 OrbitPoint(Vector2 center, float radius, float angle) =>
        center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
}

internal sealed class DanmakuJaxEnergyBallRuntime
{
    internal Vector2 OrbitCenter { get; init; }

    internal float OrbitRadius { get; init; }

    internal float AngleRadians { get; set; }

    internal float AngularVelocityRadians { get; init; }

    internal float SpinRadians { get; set; }

    /// <summary>直线飞，不公转。蛇行扼杀者甩动时吊着的贾克斯果射出来的那种。</summary>
    internal bool Straight { get; init; }

    internal Vector2 Center { get; set; }

    internal Vector2 ShotVelocity { get; init; }

    internal float LifeLeft { get; set; }

    internal Line2D? Trail { get; set; }
}
