using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// 缩小甲虫弧形光波：<c>id=10</c> 专用；无伤害，弧段各点独立碰框反弹，接触灵魂施加缩小。
/// </summary>
internal static class DanmakuShrinkWaveBullet
{
    internal const string TypeId = "shrink_wave";

    internal const float ShrinkFractionPerTouch = 0.04f;

    internal const float DefaultGrazePoints = 1.5f;

    /// <summary>自发射起的存活时长（秒）。</summary>
    internal const float LifeSeconds = 2f;

    /// <summary>存活末段的渐隐时长（秒）。</summary>
    internal const float FadeOutSeconds = 0.1f;

    private const float FadeStartSeconds = LifeSeconds - FadeOutSeconds;

    /// <summary>弧圆心半径（像素）；越大曲率越小。</summary>
    internal const float DefaultArcRadius = 72f;

    private const float SegmentHitRadius = 6f;

    private static readonly Vector2 SegmentHitboxSize = new(SegmentHitRadius * 2f, SegmentHitRadius * 2f);

    internal static bool CanApplyShrink(DanmakuBullet bullet) =>
        bullet.ShrinkWaveRuntime is { IsFading: false };

    internal static DanmakuBullet Create(Vector2 emitterCenter, Vector2 velocity, float arcRadius = DefaultArcRadius)
    {
        var runtime = new DanmakuShrinkWaveRuntime { ArcRadius = arcRadius };
        var facing = velocity.LengthSquared() > 0.0001f ? velocity.Angle() : -Mathf.Pi * 0.5f;
        DanmakuShrinkWaveVisual.BuildWorldArc(emitterCenter, arcRadius, facing, runtime.Segments, velocity);

        var bounds = ComputeSegmentBounds(runtime.Segments, SegmentHitRadius);
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = bounds.Position,
            Velocity = velocity,
            VisualSize = bounds.Size,
            HitboxSize = SegmentHitboxSize,
            TexturePath = string.Empty,
            FlipHorizontal = false,
            GrazePoints = DefaultGrazePoints,
            Indestructible = true,
            Damage = 0,
            ShrinkWaveRuntime = runtime,
        };
    }

    internal static Rect2 GetHitbox(DanmakuBullet bullet) =>
        ComputeSegmentBounds(GetSegments(bullet), SegmentHitRadius);

    internal static bool TouchesSoul(DanmakuBullet bullet, Rect2 soulHitbox)
    {
        foreach (var segmentBox in EnumerateSegmentHitboxes(bullet))
        {
            if (DanmakuBulletCollision.Intersects(soulHitbox, segmentBox))
                return true;
        }

        return false;
    }

    internal static void CollectDebugHitboxes(DanmakuBullet bullet, Action<Rect2> add)
    {
        foreach (var segmentBox in EnumerateSegmentHitboxes(bullet))
            add(segmentBox);
    }

    private static IEnumerable<Rect2> EnumerateSegmentHitboxes(DanmakuBullet bullet)
    {
        var half = SegmentHitboxSize * 0.5f;
        foreach (var segment in GetSegments(bullet))
            yield return new Rect2(segment.Position - half, SegmentHitboxSize);
    }

    internal static void TickMotion(DanmakuBullet bullet, Rect2 bounds, float delta)
    {
        if (bullet.ShrinkWaveRuntime is not { } runtime)
            return;

        foreach (var segment in runtime.Segments)
        {
            segment.Position += segment.Velocity * delta;
            BounceSegment(segment, bounds);
        }

        var segmentBounds = ComputeSegmentBounds(runtime.Segments, SegmentHitRadius);
        bullet.Position = segmentBounds.Position;
    }

    internal static bool TickLifetime(DanmakuBullet bullet, float delta)
    {
        if (bullet.ShrinkWaveRuntime is not { } runtime)
            return true;

        runtime.AgeSeconds += delta;

        if (!runtime.IsFading && runtime.AgeSeconds >= FadeStartSeconds)
        {
            runtime.BeginFadeOut();
            runtime.ClearShrinkContacts();
        }

        return runtime.AgeSeconds >= LifeSeconds;
    }

    internal static float GetVisualAlpha(DanmakuBullet bullet)
    {
        if (bullet.ShrinkWaveRuntime is not { } runtime || !runtime.IsFading)
            return 1f;

        var t = Mathf.Clamp((runtime.AgeSeconds - FadeStartSeconds) / FadeOutSeconds, 0f, 1f);
        return 1f - t;
    }

    internal static void SyncVisual(Control node, DanmakuBullet bullet)
    {
        if (bullet.ShrinkWaveRuntime is not { } runtime)
            return;

        node.Position = bullet.Position;
        var visualSize = ComputeSegmentBounds(runtime.Segments, SegmentHitRadius).Size;
        node.Size = visualSize;
        node.CustomMinimumSize = visualSize;

        var alpha = GetVisualAlpha(bullet);
        var localPoints = BuildLocalPoints(runtime.Segments, bullet.Position);

        if (node.GetNodeOrNull("Arc") is Line2D arc)
        {
            DanmakuShrinkWaveVisual.SyncArcNode(arc, localPoints, alpha);
            return;
        }

        node.Modulate = node.Modulate with { A = alpha };
    }

    internal static void TryApplyShrinkTouch(DanmakuBullet bullet, DanmakuSoul soul, ulong playerNetId, Rect2 soulHitbox)
    {
        if (!CanApplyShrink(bullet))
            return;

        if (bullet.ShrinkWaveRuntime is not { } runtime)
            return;

        if (!TouchesSoul(bullet, soulHitbox))
        {
            EndShrinkTouch(bullet, playerNetId);
            return;
        }

        if (runtime.OverlappingPlayerNetIds.Contains(playerNetId))
            return;

        runtime.OverlappingPlayerNetIds.Add(playerNetId);
        soul.ApplyArenaShrinkFraction(ShrinkFractionPerTouch);
    }

    internal static void EndShrinkTouch(DanmakuBullet bullet, ulong playerNetId)
    {
        bullet.ShrinkWaveRuntime?.OverlappingPlayerNetIds.Remove(playerNetId);
    }

    private static IReadOnlyList<DanmakuShrinkWaveSegment> GetSegments(DanmakuBullet bullet) =>
        bullet.ShrinkWaveRuntime?.Segments ?? [];

    private static void BounceSegment(DanmakuShrinkWaveSegment segment, Rect2 bounds)
    {
        var velocity = segment.Velocity;
        var position = segment.Position;
        var margin = SegmentHitRadius;

        if (position.X < bounds.Position.X + margin)
        {
            position.X = bounds.Position.X + margin;
            if (velocity.X < 0f)
                velocity.X = Mathf.Abs(velocity.X);
        }
        else if (position.X > bounds.Position.X + bounds.Size.X - margin)
        {
            position.X = bounds.Position.X + bounds.Size.X - margin;
            if (velocity.X > 0f)
                velocity.X = -Mathf.Abs(velocity.X);
        }

        if (position.Y < bounds.Position.Y + margin)
        {
            position.Y = bounds.Position.Y + margin;
            if (velocity.Y < 0f)
                velocity.Y = Mathf.Abs(velocity.Y);
        }
        else if (position.Y > bounds.Position.Y + bounds.Size.Y - margin)
        {
            position.Y = bounds.Position.Y + bounds.Size.Y - margin;
            if (velocity.Y > 0f)
                velocity.Y = -Mathf.Abs(velocity.Y);
        }

        segment.Position = position;
        segment.Velocity = velocity;
    }

    private static Rect2 ComputeSegmentBounds(IReadOnlyList<DanmakuShrinkWaveSegment> segments, float margin)
    {
        if (segments.Count == 0)
            return new Rect2(Vector2.Zero, Vector2.Zero);

        var min = segments[0].Position;
        var max = segments[0].Position;
        for (var i = 1; i < segments.Count; i++)
        {
            var pos = segments[i].Position;
            min = min.Min(pos);
            max = max.Max(pos);
        }

        var pad = Vector2.One * margin;
        return new Rect2(min - pad, max - min + pad * 2f);
    }

    private static List<Vector2> BuildLocalPoints(IReadOnlyList<DanmakuShrinkWaveSegment> segments, Vector2 anchor)
    {
        var points = new List<Vector2>(segments.Count);
        foreach (var segment in segments)
            points.Add(segment.Position - anchor);

        return points;
    }
}
