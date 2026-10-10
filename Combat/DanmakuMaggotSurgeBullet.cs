using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// 甩动涌起：海量 maggot_2/3 沿高脚杯/漏斗轨迹上冲，撞顶后落下。
/// 涌起期间另有隐形倒置等腰三角形判定（伤害 5、不可消弹）；落下后判定消失。
/// </summary>
internal static class DanmakuMaggotSurgeBullet
{
    internal const string TypeId = "phrog_maggot_surge";

    internal const string VolumeTypeId = "phrog_maggot_surge_hit";

    internal const int RiseDamage = 5;

    internal const float RiseGrazePoints = 4f;

    internal const float GravityFieldPxPerSecSq = 520f;

    internal const float StemRadiusPx = 11f;

    internal const float FlareStartT = 0.58f;

    internal const float MinActiveHeightPx = 10f;

    private const int DebugSliceCount = 8;

    internal static string TexturePath(int variant) =>
        variant == 0 ? DanmakuBulletAssets.PhrogMaggot2 : DanmakuBulletAssets.PhrogMaggot3;

    internal static DanmakuBullet Create(
        Vector2 origin,
        float topY,
        float lateral,
        float delaySeconds,
        float riseDurationSeconds,
        float bowlRadiusPx,
        int variant,
        Vector2 visualSize)
    {
        var spinSign = Random.Shared.Next(2) == 0 ? -1f : 1f;
        var spinDeg = 90f + (float)Random.Shared.NextDouble() * 160f;
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = origin - visualSize * 0.5f,
            Velocity = Vector2.Zero,
            VisualSize = visualSize,
            HitboxSize = visualSize,
            TexturePath = TexturePath(variant),
            GrazePoints = 0f,
            Indestructible = true,
            Damage = 0,
            OutOfBoundsFadeSeconds = DanmakuMaggotBullet.FadeOutSeconds,
            RotationRadians = (float)Random.Shared.NextDouble() * Mathf.Tau,
            MaggotSurgeRuntime = new DanmakuMaggotSurgeRuntime
            {
                Origin = origin,
                TopY = topY,
                Lateral = lateral,
                DelaySeconds = delaySeconds,
                RiseDurationSeconds = Mathf.Max(0.12f, riseDurationSeconds),
                BowlRadiusPx = bowlRadiusPx,
                AngularVelocityRadians = Mathf.DegToRad(spinDeg) * spinSign,
            },
        };
    }

    internal static DanmakuBullet CreateVolume(
        Vector2 origin,
        float topY,
        float bowlRadiusPx,
        float riseDurationSeconds)
    {
        return new DanmakuBullet
        {
            TypeId = VolumeTypeId,
            Position = origin,
            Velocity = Vector2.Zero,
            VisualSize = Vector2.Zero,
            HitboxSize = Vector2.Zero,
            TexturePath = string.Empty,
            GrazePoints = RiseGrazePoints,
            Indestructible = true,
            Damage = RiseDamage,
            MaggotSurgeRuntime = new DanmakuMaggotSurgeRuntime
            {
                Origin = origin,
                TopY = topY,
                Lateral = 0f,
                DelaySeconds = 0f,
                RiseDurationSeconds = Mathf.Max(0.12f, riseDurationSeconds),
                BowlRadiusPx = bowlRadiusPx,
            },
        };
    }

    internal static bool IsVolume(DanmakuBullet bullet) =>
        bullet.TypeId == VolumeTypeId;

    internal static void TickMotion(DanmakuBullet bullet, float delta)
    {
        var rt = bullet.MaggotSurgeRuntime;
        if (rt == null)
            return;

        rt.Elapsed += delta;

        if (IsVolume(bullet))
            return;

        bullet.RotationRadians += rt.AngularVelocityRadians * delta;

        if (rt.Phase == MaggotSurgePhase.Falling)
        {
            rt.FallVelocity += new Vector2(0f, GravityFieldPxPerSecSq * delta);
            bullet.Position += rt.FallVelocity * delta;
            return;
        }

        var riseT = rt.Elapsed - rt.DelaySeconds;
        if (riseT <= 0f)
        {
            bullet.Position = rt.Origin - bullet.VisualSize * 0.5f;
            return;
        }

        var duration = rt.RiseDurationSeconds;
        var u = Mathf.Clamp(riseT / duration, 0f, 1f);
        var eased = u * u;
        var radius = RadiusAt(eased, rt.BowlRadiusPx);
        var origin = rt.Origin;
        var center = new Vector2(origin.X + rt.Lateral * radius, Mathf.Lerp(origin.Y, rt.TopY, eased));
        bullet.Position = center - bullet.VisualSize * 0.5f;

        if (u >= 1f)
            BeginFall(bullet, rt);
    }

    internal static void BeginFall(DanmakuBullet bullet, DanmakuMaggotSurgeRuntime rt)
    {
        if (rt.Phase == MaggotSurgePhase.Falling)
            return;

        rt.Phase = MaggotSurgePhase.Falling;
        if (IsVolume(bullet))
        {
            bullet.Consumed = true;
            return;
        }

        rt.FallVelocity = new Vector2(rt.Lateral * 55f, -30f);
    }

    internal static bool TickLifetime(DanmakuBullet bullet, Rect2 playableBounds, float delta)
    {
        if (IsVolume(bullet))
            return bullet.Consumed || bullet.MaggotSurgeRuntime?.Phase == MaggotSurgePhase.Falling;

        return DanmakuBulletOutOfBoundsLifetime.Tick(bullet, playableBounds, delta);
    }

    internal static bool CanDamage(DanmakuBullet bullet) =>
        IsVolume(bullet)
        && bullet.MaggotSurgeRuntime is { Phase: MaggotSurgePhase.Rising }
        && TryGetTriangle(bullet, out _, out _, out _);

    internal static bool CanGraze(DanmakuBullet bullet) =>
        CanDamage(bullet);

    internal static bool TouchesSoul(DanmakuBullet bullet, Rect2 soulHitbox) =>
        TouchesRect(bullet, soulHitbox);

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        if (!TryGetTriangle(bullet, out var apex, out var topY, out var halfW))
            return new Rect2(bullet.Position, Vector2.Zero);

        return new Rect2(apex.X - halfW, topY, halfW * 2f, apex.Y - topY);
    }

    internal static void CollectDebugHitboxes(DanmakuBullet bullet, Action<Rect2> add)
    {
        if (!TryGetTriangle(bullet, out var apex, out var topY, out var halfW))
            return;

        var height = apex.Y - topY;
        if (height <= 0f)
            return;

        for (var i = 0; i < DebugSliceCount; i++)
        {
            var t0 = i / (float)DebugSliceCount;
            var t1 = (i + 1) / (float)DebugSliceCount;
            var y0 = Mathf.Lerp(apex.Y, topY, t0);
            var y1 = Mathf.Lerp(apex.Y, topY, t1);
            var sliceHalf = halfW * t1;
            var y = Mathf.Min(y0, y1);
            add(new Rect2(apex.X - sliceHalf, y, sliceHalf * 2f, Mathf.Abs(y1 - y0)));
        }
    }

    internal static bool IsRising(DanmakuBullet bullet) =>
        bullet.TypeId == TypeId && bullet.MaggotSurgeRuntime is { Phase: MaggotSurgePhase.Rising };

    internal static Vector2 ResolveVisualSize(int variant)
    {
        var path = TexturePath(variant);
        if (!ResourceLoader.Exists(path))
            return variant == 0 ? new Vector2(28f, 9f) : new Vector2(24f, 11f);

        var texture = GD.Load<Texture2D>(path);
        return texture?.GetSize() ?? new Vector2(26f, 10f);
    }

    internal static float RadiusAt(float t, float bowlRadiusPx)
    {
        if (t < FlareStartT)
            return StemRadiusPx;

        var u = (t - FlareStartT) / (1f - FlareStartT);
        return Mathf.Lerp(StemRadiusPx, bowlRadiusPx, u * u);
    }

    internal static bool TryGetTriangle(DanmakuBullet bullet, out Vector2 apex, out float topY, out float halfW)
    {
        apex = default;
        topY = 0f;
        halfW = 0f;
        if (!IsVolume(bullet) || bullet.MaggotSurgeRuntime is not { } rt)
            return false;

        if (rt.Phase != MaggotSurgePhase.Rising)
            return false;

        var riseT = rt.Elapsed - rt.DelaySeconds;
        if (riseT <= 0f)
            return false;

        var u = Mathf.Clamp(riseT / rt.RiseDurationSeconds, 0f, 1f);
        var eased = u * u;
        apex = rt.Origin;
        topY = Mathf.Lerp(rt.Origin.Y, rt.TopY, eased);
        halfW = eased * rt.BowlRadiusPx;
        return apex.Y - topY >= MinActiveHeightPx && halfW >= 1f;
    }

    /// <summary>
    /// 倒置等腰三角形（尖在覆盖顶中点、底边朝框顶变宽）与 AABB 相交。
    /// 重叠区内三角形最宽处在更靠近框顶的一边。
    /// </summary>
    private static bool TouchesRect(DanmakuBullet bullet, Rect2 rect)
    {
        if (!TryGetTriangle(bullet, out var apex, out var topY, out var halfW))
            return false;

        if (rect.Size.X <= 0f || rect.Size.Y <= 0f)
            return false;

        var rectLeft = rect.Position.X;
        var rectRight = rect.End.X;
        var rectTop = rect.Position.Y;
        var rectBottom = rect.End.Y;
        if (rectBottom < topY || rectTop > apex.Y)
            return false;

        var height = apex.Y - topY;
        if (height <= 0.01f)
            return false;

        var overlapTop = Mathf.Max(rectTop, topY);
        var sliceHalf = halfW * ((apex.Y - overlapTop) / height);
        if (apex.X >= rectLeft && apex.X <= rectRight)
            return sliceHalf >= 0f;

        var dx = apex.X < rectLeft ? rectLeft - apex.X : apex.X - rectRight;
        return dx <= sliceHalf;
    }
}

internal enum MaggotSurgePhase
{
    Rising,
    Falling,
}

internal sealed class DanmakuMaggotSurgeRuntime
{
    internal Vector2 Origin { get; init; }

    internal float TopY { get; init; }

    internal float Lateral { get; init; }

    internal float DelaySeconds { get; init; }

    internal float RiseDurationSeconds { get; init; }

    internal float BowlRadiusPx { get; init; }

    internal float Elapsed { get; set; }

    internal Vector2 FallVelocity { get; set; }

    internal MaggotSurgePhase Phase { get; set; }

    internal float AngularVelocityRadians { get; init; }
}
