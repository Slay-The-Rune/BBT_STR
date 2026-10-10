using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// Rotating Slash 刀光判定弹：释放后可擦弹（GP=7）、不可消弹；视觉由 <see cref="DanmakuRotatingSlashFxHost"/> 同步。
/// </summary>
internal static class DanmakuRotatingSlashBeamBullet
{
    internal const string TypeId = "rotating_slash_beam";

    internal const float DefaultGrazePoints = 7f;

    internal const float InitialWidth = 64f;

    /// <summary>碰撞半宽相对视觉宽度的比例（刀光粗、伤害贴中线）。</summary>
    internal const float HitboxWidthScale = 0.67f;

    /// <summary>碰撞半宽上限（像素）。</summary>
    internal const float HitboxHalfWidthMaxPx = 16f;

    /// <summary>擦弹半宽相对视觉宽度（接近整条刀光可见宽度）。</summary>
    internal const float GrazeWidthScale = 1f;

    /// <summary>擦弹半宽上限（像素）。</summary>
    internal const float GrazeHalfWidthMaxPx = 96f;

    /// <summary>宽度低于此仍可擦弹（伤害已关）。</summary>
    internal const float GrazeMinWidth = 1f;

    internal static DanmakuBullet Create(
        Vector2 origin,
        float directionDegrees,
        bool slashDirPositive,
        int damage,
        DanmakuRotatingSlashFxHost.BeamVisual visual)
    {
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = origin,
            Velocity = Vector2.Zero,
            VisualSize = Vector2.Zero,
            HitboxSize = Vector2.Zero,
            TexturePath = string.Empty,
            FlipHorizontal = false,
            GrazePoints = DefaultGrazePoints,
            Indestructible = true,
            Damage = damage,
            RotatingSlashRuntime = new DanmakuRotatingSlashRuntime
            {
                Origin = origin,
                DirectionDegrees = directionDegrees,
                SlashDirPositive = slashDirPositive,
                Width = InitialWidth,
                ImageAlpha = 1f,
                Visual = visual,
            },
        };
    }

    internal static bool CanDamage(DanmakuBullet bullet) =>
        bullet.RotatingSlashRuntime is { } rt && rt.Width >= 12f && rt.ImageAlpha > 0.05f;

    /// <summary>擦弹窗口长于伤害：刀光收束阶段仍可擦。</summary>
    internal static bool CanGraze(DanmakuBullet bullet) =>
        bullet.RotatingSlashRuntime is { } rt && rt.Width >= GrazeMinWidth && rt.ImageAlpha > 0.02f;

    internal static bool TouchesSoul(DanmakuBullet bullet, Rect2 soulHitbox) =>
        bullet.RotatingSlashRuntime is { } rt
        && DanmakuRotatingSlashMath.TouchesPoint(
            rt.Origin,
            rt.DirectionDegrees,
            GetHitboxHalfWidth(rt.Width),
            rt.ImageAlpha,
            soulHitbox.GetCenter());

    /// <summary>grazemask 整块与擦弹带相交即可，收束到很细仍可擦。</summary>
    internal static bool TouchesGraze(DanmakuBullet bullet, Rect2 grazeMaskHitbox) =>
        bullet.RotatingSlashRuntime is { } rt
        && CanGraze(bullet)
        && DanmakuRotatingSlashMath.TouchesRect(
            rt.Origin,
            rt.DirectionDegrees,
            GetGrazeHalfWidth(rt.Width),
            rt.ImageAlpha,
            grazeMaskHitbox);

    internal static float GetHitboxHalfWidth(float visualWidth) =>
        Mathf.Min(visualWidth * HitboxWidthScale, HitboxHalfWidthMaxPx);

    internal static float GetGrazeHalfWidth(float visualWidth) =>
        Mathf.Min(visualWidth * GrazeWidthScale, GrazeHalfWidthMaxPx);

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        if (bullet.RotatingSlashRuntime is not { } rt || !CanDamage(bullet))
            return new Rect2(bullet.Position, Vector2.Zero);

        DanmakuRotatingSlashMath.GetTrianglePoints(
            rt.Origin,
            rt.DirectionDegrees,
            GetHitboxHalfWidth(rt.Width),
            rt.ImageAlpha,
            rt.SlashDirPositive,
            out var p0,
            out var p1,
            out var p2);

        var minX = Mathf.Min(p0.X, Mathf.Min(p1.X, p2.X));
        var minY = Mathf.Min(p0.Y, Mathf.Min(p1.Y, p2.Y));
        var maxX = Mathf.Max(p0.X, Mathf.Max(p1.X, p2.X));
        var maxY = Mathf.Max(p0.Y, Mathf.Max(p1.Y, p2.Y));
        return new Rect2(minX, minY, maxX - minX, maxY - minY);
    }

    /// <summary>按 30fps 语义衰减；返回 true 表示应移除。</summary>
    internal static bool TickLifetime(DanmakuBullet bullet, float delta)
    {
        if (bullet.RotatingSlashRuntime is not { } rt)
            return true;

        var frame = delta * 30f;
        if (rt.AgeFrames >= 1f)
        {
            rt.Width *= Mathf.Pow(0.66f, frame);
            rt.ImageAlpha *= Mathf.Pow(0.66f, frame);
        }

        rt.AgeFrames += frame;
        if (rt.Visual != null)
        {
            rt.Visual.Width = rt.Width;
            rt.Visual.ImageAlpha = rt.ImageAlpha;
            rt.Visual.Sync();
        }

        return rt.Width < 0.5f;
    }
}

internal sealed class DanmakuRotatingSlashRuntime
{
    internal Vector2 Origin { get; init; }

    internal float DirectionDegrees { get; init; }

    internal bool SlashDirPositive { get; init; }

    internal float Width { get; set; }

    internal float ImageAlpha { get; set; }

    internal float AgeFrames { get; set; }

    internal DanmakuRotatingSlashFxHost.BeamVisual? Visual { get; init; }
}
