using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// 小刀刀扇弹幕 primitive：<c>knifefan.png</c>（柄锚点）、灰色蒙版、可选框外渐隐、曲轨。
/// </summary>
internal static class DanmakuKnifeFanBullet
{
    internal const string TypeId = "knife_fan";

    internal const float DefaultGrazePoints = 2f;

    private const float DrFps = 30f;

    private const float FrameSeconds = 1f / DrFps;

    private const float BloomSpeedRampSeconds = 6f * FrameSeconds;

    private const float BloomScaleLerpSeconds = 4f * FrameSeconds;

    private const float BloomAngularDecaySeconds = 50f * FrameSeconds;

    private const float BloomOutOfBoundsFadeSeconds = 10f * FrameSeconds;

    private const float GridSweepOutOfBoundsFadeSeconds = BloomOutOfBoundsFadeSeconds;

    private const float BloomDegreesPerDrFrame = 2.5f;

    /// <summary>刃部宽度约占贴图（柄锚点向左）；高度取贴图中部比例，避免整图 AABB。</summary>
    private const float HurtboxWidthFraction = 0.68f;

    private const float HurtboxHeightFraction = 0.62f;

    private static readonly Color GrayMaskTint = new(0.5f, 0.5f, 0.5f, 1f);

    private static Vector2? _visualSize;

    /// <summary>刀刃朝左、柄锚点在贴图最右端中点。</summary>
    internal static Vector2 HandleAnchorOffset(Vector2 visualSize) =>
        new(visualSize.X, visualSize.Y * 0.5f);

    internal static Vector2 GetVisualSize()
    {
        if (_visualSize.HasValue)
            return _visualSize.Value;

        if (ResourceLoader.Exists(DanmakuBulletAssets.KnifeFan))
            _visualSize = GD.Load<Texture2D>(DanmakuBulletAssets.KnifeFan).GetSize();
        else
            _visualSize = new Vector2(16f, 8f);

        return _visualSize.Value;
    }

    /// <param name="outOfBoundsFadeSeconds">
    /// 完全离开可玩区后的渐隐秒数；<c>null</c> 立即移除。由 pattern 按弹配置，无全局默认。
    /// </param>
    internal static DanmakuBullet CreateMoving(
        Vector2 anchorPosition,
        Vector2 velocity,
        float rotationRadians,
        int damage,
        bool grayMasked = false,
        float? outOfBoundsFadeSeconds = null)
    {
        var visualSize = GetVisualSize();
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = anchorPosition,
            Velocity = velocity,
            VisualSize = visualSize,
            HitboxSize = visualSize,
            TexturePath = DanmakuBulletAssets.KnifeFan,
            FlipHorizontal = false,
            GrazePoints = DefaultGrazePoints,
            Indestructible = false,
            Damage = damage,
            RotationRadians = rotationRadians,
            GrayMasked = grayMasked,
            OutOfBoundsFadeSeconds = outOfBoundsFadeSeconds,
        };
    }

    /// <summary>井字格直线掠过：灰蒙版预警 → 激活后匀速横穿可玩区。</summary>
    internal static DanmakuBullet CreateGridSweep(
        Vector2 anchorPosition,
        float directionRadians,
        float activateAfterSeconds,
        float moveSpeed,
        int damage,
        float fadeMarginPx,
        float offScreenMarginPx,
        float visualScaleX = 0.9f,
        float visualScaleY = 0.9f)
    {
        var visualSize = GetVisualSize();

        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = anchorPosition,
            Velocity = Vector2.Zero,
            VisualSize = visualSize,
            HitboxSize = visualSize,
            TexturePath = DanmakuBulletAssets.KnifeFan,
            FlipHorizontal = false,
            GrazePoints = DefaultGrazePoints,
            Indestructible = false,
            Damage = damage,
            RotationRadians = directionRadians - Mathf.Pi,
            GrayMasked = true,
            OutOfBoundsFadeSeconds = GridSweepOutOfBoundsFadeSeconds,
            KnifeFanRuntime = new DanmakuKnifeFanRuntime
            {
                ActivateAfterSeconds = activateAfterSeconds,
                FlipSign = 1f,
                TargetMoveSpeed = moveSpeed,
                SpeedRampSeconds = 0f,
                DirectionRadians = directionRadians,
                VisualRotationRadians = directionRadians - Mathf.Pi,
                InitialAngularVelocity = 0f,
                AngularVelocity = 0f,
                AngularDecaySeconds = 0f,
                SpinSpeedRadians = 0f,
                InitialVisualScaleX = visualScaleX,
                InitialVisualScaleY = visualScaleY,
                TargetVisualScaleX = visualScaleX,
                TargetVisualScaleY = visualScaleY,
                ScaleLerpSeconds = BloomScaleLerpSeconds,
                VisualScaleX = visualScaleX,
                VisualScaleY = visualScaleY,
                FadeMarginPx = fadeMarginPx,
                OffScreenMarginPx = offScreenMarginPx,
            },
        };
    }

    internal static DanmakuBullet CreateBloom(
        Vector2 anchorPosition,
        float petalDirectionRadians,
        float flipSign,
        int damage,
        float fadeMarginPx,
        float offScreenMarginPx,
        float targetMoveSpeed,
        float warningScaleX,
        float warningScaleY,
        float activeScaleX,
        float activeScaleY)
    {
        var visualSize = GetVisualSize();
        var angularVelocity = Mathf.DegToRad(BloomDegreesPerDrFrame) * flipSign * DrFps;
        var spinSpeed = angularVelocity;

        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = anchorPosition,
            Velocity = Vector2.Zero,
            VisualSize = visualSize,
            HitboxSize = visualSize,
            TexturePath = DanmakuBulletAssets.KnifeFan,
            FlipHorizontal = false,
            GrazePoints = DefaultGrazePoints,
            Indestructible = false,
            Damage = damage,
            RotationRadians = petalDirectionRadians - Mathf.Pi,
            GrayMasked = true,
            OutOfBoundsFadeSeconds = BloomOutOfBoundsFadeSeconds,
            KnifeFanRuntime = new DanmakuKnifeFanRuntime
            {
                ActivateAfterSeconds = null,
                FlipSign = flipSign,
                TargetMoveSpeed = targetMoveSpeed,
                SpeedRampSeconds = BloomSpeedRampSeconds,
                DirectionRadians = petalDirectionRadians,
                VisualRotationRadians = petalDirectionRadians - Mathf.Pi,
                InitialAngularVelocity = angularVelocity,
                AngularVelocity = angularVelocity,
                AngularDecaySeconds = BloomAngularDecaySeconds,
                SpinSpeedRadians = spinSpeed,
                InitialVisualScaleX = warningScaleX,
                InitialVisualScaleY = warningScaleY,
                TargetVisualScaleX = activeScaleX,
                TargetVisualScaleY = activeScaleY,
                ScaleLerpSeconds = BloomScaleLerpSeconds,
                VisualScaleX = warningScaleX,
                VisualScaleY = warningScaleY,
                FadeMarginPx = fadeMarginPx,
                OffScreenMarginPx = offScreenMarginPx,
            },
        };
    }

    /// <inheritdoc cref="CreateMoving"/>
    internal static DanmakuBullet CreateCurved(
        Vector2 startAnchor,
        Vector2 endAnchor,
        Vector2 controlAnchor,
        float durationSeconds,
        float rotationRadians,
        int damage,
        bool grayMasked = false,
        float? outOfBoundsFadeSeconds = null)
    {
        var visualSize = GetVisualSize();
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = startAnchor,
            Velocity = Vector2.Zero,
            VisualSize = visualSize,
            HitboxSize = visualSize,
            TexturePath = DanmakuBulletAssets.KnifeFan,
            FlipHorizontal = false,
            GrazePoints = DefaultGrazePoints,
            Indestructible = false,
            Damage = damage,
            RotationRadians = rotationRadians,
            GrayMasked = grayMasked,
            OutOfBoundsFadeSeconds = outOfBoundsFadeSeconds,
            CurvedMotion = new DanmakuKnifeFanCurvedMotion
            {
                StartAnchor = startAnchor,
                EndAnchor = endAnchor,
                ControlAnchor = controlAnchor,
                DurationSeconds = durationSeconds,
            },
        };
    }

    internal static void ClearGrayMask(DanmakuBullet bullet) => bullet.GrayMasked = false;

    internal static void TickMotion(DanmakuBullet bullet, float delta)
    {
        if (bullet.KnifeFanRuntime is { } runtime)
        {
            TickBloomMotion(bullet, runtime, delta);
            return;
        }

        if (bullet.CurvedMotion is { } motion)
        {
            motion.ElapsedSeconds += delta;
            bullet.Position = motion.SampleAnchor();
            return;
        }

        bullet.Position += bullet.Velocity * delta;
    }

    /// <summary>框外渐隐与远距移除；返回 <c>true</c> 时应从弹场移除。</summary>
    internal static bool TickLifetime(DanmakuBullet bullet, Rect2 playableBounds, float delta)
    {
        if (bullet.KnifeFanRuntime is { } runtime)
        {
            if (!runtime.CanDamage)
                return false;

            if (IsFarOffScreen(bullet, playableBounds, runtime.OffScreenMarginPx))
                return true;

            if (!IsBeyondFadeMargin(bullet, playableBounds, runtime.FadeMarginPx))
                return false;

            if (bullet.OutOfBoundsFadeSeconds is not float fadeSeconds || fadeSeconds <= 0f)
                return true;

            bullet.FadeOutElapsed ??= 0f;
            bullet.FadeOutElapsed += delta;
            return bullet.FadeOutElapsed >= fadeSeconds;
        }

        return DanmakuBulletOutOfBoundsLifetime.Tick(bullet, playableBounds, delta);
    }

    internal static bool CanDamage(DanmakuBullet bullet) =>
        bullet.KnifeFanRuntime is not { CanDamage: false };

    private static void TickBloomMotion(DanmakuBullet bullet, DanmakuKnifeFanRuntime runtime, float delta)
    {
        runtime.TimeSinceSpawn += delta;

        if (!runtime.CanDamage
            && runtime.ActivateAfterSeconds is float activateDelay
            && runtime.TimeSinceSpawn >= activateDelay)
            ActivateBloom(bullet);

        if (runtime.CanDamage)
        {
            var activeElapsed = runtime.ActivatedAtTime is float activatedAt
                ? runtime.TimeSinceSpawn - activatedAt
                : 0f;

            runtime.SpeedRampElapsed = Mathf.Min(
                runtime.SpeedRampSeconds,
                runtime.SpeedRampElapsed + delta);
            var speedT = runtime.SpeedRampSeconds <= 0f
                ? 1f
                : runtime.SpeedRampElapsed / runtime.SpeedRampSeconds;
            runtime.MoveSpeed = Mathf.Lerp(0f, runtime.TargetMoveSpeed, speedT);

            var decayT = runtime.AngularDecaySeconds <= 0f
                ? 1f
                : Mathf.Clamp(activeElapsed, 0f, runtime.AngularDecaySeconds) / runtime.AngularDecaySeconds;

            runtime.AngularVelocity = Mathf.Lerp(runtime.InitialAngularVelocity, 0f, decayT);
            var spinSpeed = Mathf.Lerp(runtime.SpinSpeedRadians, 0f, decayT);

            runtime.DirectionRadians += runtime.AngularVelocity * delta;
            runtime.VisualRotationRadians += spinSpeed * delta;

            bullet.Position += Vector2.FromAngle(runtime.DirectionRadians) * runtime.MoveSpeed * delta;

            runtime.ScaleLerpElapsed = Mathf.Min(
                runtime.ScaleLerpSeconds,
                runtime.ScaleLerpElapsed + delta);
            var scaleT = runtime.ScaleLerpSeconds <= 0f
                ? 1f
                : runtime.ScaleLerpElapsed / runtime.ScaleLerpSeconds;
            runtime.VisualScaleX = Mathf.Lerp(runtime.InitialVisualScaleX, runtime.TargetVisualScaleX, scaleT);
            runtime.VisualScaleY = Mathf.Lerp(runtime.InitialVisualScaleY, runtime.TargetVisualScaleY, scaleT);
        }

        bullet.RotationRadians = runtime.VisualRotationRadians;
    }

    internal static void ActivateBloom(DanmakuBullet bullet)
    {
        if (bullet.KnifeFanRuntime is not { } runtime || runtime.CanDamage)
            return;

        runtime.CanDamage = true;
        runtime.MaskAlpha = 1f;
        runtime.ScaleLerpElapsed = 0f;
        runtime.ActivatedAtTime = runtime.TimeSinceSpawn;
        bullet.GrayMasked = false;
    }

    private static bool IsBeyondFadeMargin(DanmakuBullet bullet, Rect2 playableBounds, float marginPx)
    {
        var outerBounds = playableBounds.Grow(marginPx);
        return !outerBounds.Intersects(GetVisualBounds(bullet), includeBorders: true);
    }

    private static bool IsFarOffScreen(DanmakuBullet bullet, Rect2 playableBounds, float marginPx)
    {
        var hitbox = GetVisualBounds(bullet);
        var outer = playableBounds.Grow(marginPx);
        return hitbox.Position.X + hitbox.Size.X < outer.Position.X
            || hitbox.Position.X > outer.Position.X + outer.Size.X
            || hitbox.Position.Y + hitbox.Size.Y < outer.Position.Y
            || hitbox.Position.Y > outer.Position.Y + outer.Size.Y;
    }

    internal static Color GetSpriteModulate(DanmakuBullet bullet)
    {
        var baseTint = bullet.GrayMasked ? GrayMaskTint : Colors.White;
        var alpha = DanmakuBulletOutOfBoundsLifetime.GetAlpha(bullet);

        if (bullet.KnifeFanRuntime is { } runtime)
            alpha *= runtime.MaskAlpha;

        return baseTint with { A = alpha * baseTint.A };
    }

    internal static Vector2 GetVisualScale(DanmakuBullet bullet) =>
        bullet.KnifeFanRuntime is { } runtime
            ? new Vector2(runtime.VisualScaleX, runtime.VisualScaleY)
            : Vector2.One;

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        var scaledSize = bullet.VisualSize * GetVisualScale(bullet);
        var hurtSize = new Vector2(
            scaledSize.X * HurtboxWidthFraction,
            scaledSize.Y * HurtboxHeightFraction);
        return ComputeRotatedBounds(
            bullet.Position,
            hurtSize,
            GetHurtboxRotationRadians(bullet));
    }

    internal static Rect2 GetVisualBounds(DanmakuBullet bullet) =>
        ComputeRotatedBounds(
            bullet.Position,
            bullet.VisualSize,
            bullet.RotationRadians,
            GetVisualScale(bullet));

    private static float GetHurtboxRotationRadians(DanmakuBullet bullet) =>
        bullet.KnifeFanRuntime is { } runtime
            ? runtime.DirectionRadians - Mathf.Pi
            : bullet.RotationRadians;

    internal static void SyncVisual(Control root, DanmakuBullet bullet)
    {
        root.Position = bullet.Position;
        root.Rotation = bullet.RotationRadians;

        if (root.GetNodeOrNull("Sprite") is TextureRect sprite)
        {
            sprite.Modulate = GetSpriteModulate(bullet);
            var scale = GetVisualScale(bullet);
            var visualSize = bullet.VisualSize;
            sprite.Size = visualSize;
            sprite.Scale = scale;
            sprite.Position = new Vector2(
                -visualSize.X * scale.X,
                -visualSize.Y * scale.Y * 0.5f);
        }
    }

    private static Rect2 ComputeRotatedBounds(
        Vector2 anchor,
        Vector2 size,
        float rotationRadians)
    {
        var halfHeight = size.Y * 0.5f;
        var localCorners = new[]
        {
            new Vector2(-size.X, -halfHeight),
            new Vector2(0f, -halfHeight),
            new Vector2(-size.X, halfHeight),
            new Vector2(0f, halfHeight),
        };

        var cos = Mathf.Cos(rotationRadians);
        var sin = Mathf.Sin(rotationRadians);
        var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);

        foreach (var local in localCorners)
        {
            var world = anchor + new Vector2(
                local.X * cos - local.Y * sin,
                local.X * sin + local.Y * cos);
            min.X = Mathf.Min(min.X, world.X);
            min.Y = Mathf.Min(min.Y, world.Y);
            max.X = Mathf.Max(max.X, world.X);
            max.Y = Mathf.Max(max.Y, world.Y);
        }

        return new Rect2(min, max - min);
    }

    private static Rect2 ComputeRotatedBounds(
        Vector2 anchor,
        Vector2 visualSize,
        float rotationRadians,
        Vector2 visualScale)
    {
        var scaledSize = visualSize * visualScale;
        return ComputeRotatedBounds(anchor, scaledSize, rotationRadians);
    }
}
