using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>毛绒伏地虫酸液黏球：贝塞尔弧飞入；离场渐隐同刀扇；拖尾对齐原版喷雾。</summary>
internal static class DanmakuAcidGoopBullet
{
    internal const string TypeId = "fuzzy_wurm_acid";

    internal const float GrazePoints = 3f;

    internal const float HitSpeedMultiplier = 0.93f;

    /// <summary>飞行时长（秒）——越短越快。</summary>
    internal const float DefaultFlightSeconds = 0.52f;

    /// <summary>弧顶相对 start/aim 较高点再抬高多少（px）。</summary>
    internal const float DefaultApexLiftPx = 220f;

    /// <summary>对齐刀扇 id=1：离场后 10 个 DR 帧渐隐（30fps → ~0.33s）。</summary>
    private const float OutOfBoundsFadeSeconds = 10f / 30f;

    /// <summary>新版 loaded_acid 已是细长滴状，接近 1:1 显示。</summary>
    private const float VisualScale = 1.35f;

    private const float FarCullMarginPx = 1000f;

    /// <summary>原版 TrailParticles 染色。</summary>
    private static readonly Color TrailTint = new(0.109804f, 0.552941f, 0.6f, 0.55f);

    private static Vector2? _baseTextureSize;

    internal static Vector2 GetVisualSize()
    {
        Vector2 baseSize;
        if (ResourceLoader.Exists(DanmakuBulletAssets.FuzzyWurmLoadedAcid))
            baseSize = GD.Load<Texture2D>(DanmakuBulletAssets.FuzzyWurmLoadedAcid).GetSize();
        else
            baseSize = _baseTextureSize ?? new Vector2(32f, 80f);

        _baseTextureSize = baseSize;
        return baseSize * VisualScale;
    }

    /// <summary>二次贝塞尔：P0 起点 → P1 高弧控制点 → P2 瞄准点。</summary>
    internal static DanmakuBullet CreateArc(
        Vector2 startCenter,
        Vector2 aimCenter,
        int damage,
        float flightSeconds = DefaultFlightSeconds,
        float apexLiftPx = DefaultApexLiftPx)
    {
        flightSeconds = Mathf.Clamp(flightSeconds, 0.28f, 1.2f);
        var higher = Mathf.Min(startCenter.Y, aimCenter.Y);
        var control = new Vector2(
            Mathf.Lerp(startCenter.X, aimCenter.X, 0.45f),
            higher - apexLiftPx);

        var visualSize = GetVisualSize();
        var initialTangent = SampleBezierDerivative(startCenter, control, aimCenter, 0f);
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = startCenter - visualSize * 0.5f,
            Velocity = initialTangent,
            VisualSize = visualSize,
            HitboxSize = new Vector2(visualSize.X * 0.5f, visualSize.Y * 0.65f),
            TexturePath = DanmakuBulletAssets.FuzzyWurmLoadedAcid,
            FlipHorizontal = false,
            GrazePoints = GrazePoints,
            Indestructible = false,
            Damage = damage,
            RotationRadians = VelocityToRotation(initialTangent),
            OutOfBoundsFadeSeconds = OutOfBoundsFadeSeconds,
            AcidGoopRuntime = new DanmakuAcidGoopRuntime
            {
                P0 = startCenter,
                P1 = control,
                P2 = aimCenter,
                DurationSeconds = flightSeconds,
            },
        };
    }

    internal static void TickMotion(DanmakuBullet bullet, float delta)
    {
        var runtime = bullet.AcidGoopRuntime;
        if (runtime == null)
        {
            bullet.Position += bullet.Velocity * delta;
            return;
        }

        runtime.ElapsedSeconds += delta;
        var uRaw = runtime.ElapsedSeconds / Mathf.Max(0.001f, runtime.DurationSeconds);
        var tangentAtEnd = SampleBezierDerivative(runtime.P0, runtime.P1, runtime.P2, 1f);
        var center = uRaw <= 1f
            ? SampleBezier(runtime.P0, runtime.P1, runtime.P2, uRaw)
            : runtime.P2 + tangentAtEnd.Normalized() * (uRaw - 1f) * tangentAtEnd.Length() * runtime.DurationSeconds;

        var visualSize = bullet.VisualSize;
        bullet.Position = center - visualSize * 0.5f;
        var deriv = SampleBezierDerivative(runtime.P0, runtime.P1, runtime.P2, Mathf.Clamp(uRaw, 0f, 1f));
        if (deriv.LengthSquared() > 0.001f)
            bullet.RotationRadians = VelocityToRotation(deriv);
    }

    internal static bool TickLifetime(DanmakuBullet bullet, Rect2 playableBounds, float delta)
    {
        var runtime = bullet.AcidGoopRuntime;
        if (runtime == null)
            return true;

        runtime.AliveSeconds += delta;

        var hitbox = GetHitbox(bullet);
        var inside = playableBounds.Intersects(hitbox, includeBorders: true);
        var center = hitbox.GetCenter();

        if (inside)
        {
            runtime.HasEnteredPlayable = true;
            if (bullet.FadeOutElapsed.HasValue)
                bullet.FadeOutElapsed = null;
            return false;
        }

        // 入场前允许框外（嘴口在框外）；仅远裁 / 超时。
        if (!runtime.HasEnteredPlayable)
        {
            var far =
                center.X < playableBounds.Position.X - FarCullMarginPx
                || center.X > playableBounds.End.X + FarCullMarginPx
                || center.Y < playableBounds.Position.Y - FarCullMarginPx
                || center.Y > playableBounds.End.Y + FarCullMarginPx;
            return far || runtime.AliveSeconds > 4f;
        }

        // 进过框后再离场：同刀扇 id=1 OutOfBoundsFade。
        return DanmakuBulletOutOfBoundsLifetime.Tick(bullet, playableBounds, delta);
    }

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        var visualCenter = bullet.Position + bullet.VisualSize * 0.5f;
        return new Rect2(visualCenter - bullet.HitboxSize * 0.5f, bullet.HitboxSize);
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        node.Size = data.VisualSize;
        node.CustomMinimumSize = data.VisualSize;
        node.PivotOffset = data.VisualSize * 0.5f;
        node.Rotation = data.RotationRadians;
        node.Position = data.Position;
        var alpha = DanmakuBulletOutOfBoundsLifetime.GetAlpha(data);
        node.Modulate = Colors.White with { A = alpha };
        node.Visible = true;
        // 相对弹场保持 0，避免绝对 Z 顶穿顶栏。
        node.ZIndex = 0;

        if (node.GetNodeOrNull("Sprite") is TextureRect sprite)
        {
            sprite.Size = data.VisualSize;
            sprite.Position = Vector2.Zero;
            sprite.Modulate = Colors.White with { A = alpha };
        }

        if (node.GetNodeOrNull("Trail") is CpuParticles2D trail)
        {
            trail.Position = node.PivotOffset;
            trail.Direction = Vector2.Down;
            trail.Emitting = alpha > 0.05f;
            trail.Modulate = Colors.White with { A = alpha };
        }
    }

    /// <summary>在弹幕节点上挂原版风味的酸液粒子拖尾。</summary>
    internal static void AttachTrail(Control bulletNode)
    {
        if (bulletNode.GetNodeOrNull("Trail") != null)
            return;

        var trail = new CpuParticles2D
        {
            Name = "Trail",
            ZIndex = -1,
            Amount = 28,
            Lifetime = 0.35f,
            Randomness = 0.7f,
            LifetimeRandomness = 0.5f,
            Emitting = true,
            Explosiveness = 0f,
            Spread = 40f,
            Gravity = new Vector2(0f, 420f),
            InitialVelocityMin = 40f,
            InitialVelocityMax = 160f,
            ScaleAmountMin = 0.12f,
            ScaleAmountMax = 0.28f,
            Color = TrailTint,
            LocalCoords = true,
        };

        if (ResourceLoader.Exists(DanmakuBulletAssets.FuzzyWurmAcidPart))
            trail.Texture = GD.Load<Texture2D>(DanmakuBulletAssets.FuzzyWurmAcidPart);

        trail.Position = bulletNode.PivotOffset;
        bulletNode.AddChildSafely(trail);
    }

    internal static void OnHitPlayer(ulong playerNetId)
    {
        var soul = DanmakuArenaHost.Arena?.TryGetSoulForNetId(playerNetId);
        soul?.ApplyStackedSpeedMultiplier(HitSpeedMultiplier);
    }

    private static Vector2 SampleBezier(Vector2 p0, Vector2 p1, Vector2 p2, float u)
    {
        var one = 1f - u;
        return one * one * p0 + 2f * one * u * p1 + u * u * p2;
    }

    private static Vector2 SampleBezierDerivative(Vector2 p0, Vector2 p1, Vector2 p2, float u) =>
        2f * (1f - u) * (p1 - p0) + 2f * u * (p2 - p1);

    private static float VelocityToRotation(Vector2 velocity) =>
        velocity == Vector2.Zero ? 0f : velocity.Angle() + Mathf.Pi * 0.5f;
}

/// <summary>酸液黏球：贝塞尔弧 + 框外飞入寿命。</summary>
internal sealed class DanmakuAcidGoopRuntime
{
    internal Vector2 P0 { get; init; }

    internal Vector2 P1 { get; init; }

    internal Vector2 P2 { get; init; }

    internal float DurationSeconds { get; init; }

    internal float ElapsedSeconds { get; set; }

    internal bool HasEnteredPlayable { get; set; }

    internal float AliveSeconds { get; set; }
}
