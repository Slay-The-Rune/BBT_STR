namespace BBT_STR.Combat;

/// <summary>刀扇弹绽放 pattern 专用运行时（延迟激活、弧轨、缩放、旋转）。</summary>
internal sealed class DanmakuKnifeFanRuntime
{
    internal bool CanDamage { get; set; }

    internal float TimeSinceSpawn { get; set; }

    internal float? ActivateAfterSeconds { get; init; }

    /// <summary>手动/定时激活时刻的 <see cref="TimeSinceSpawn"/>；激活后用于弧轨计时。</summary>
    internal float? ActivatedAtTime { get; set; }

    internal required float FlipSign { get; init; }

    internal float MoveSpeed { get; set; }

    internal required float TargetMoveSpeed { get; init; }

    internal required float SpeedRampSeconds { get; init; }

    internal float SpeedRampElapsed { get; set; }

    internal float DirectionRadians { get; set; }

    internal float AngularVelocity { get; set; }

    internal required float InitialAngularVelocity { get; init; }

    internal required float AngularDecaySeconds { get; init; }

    /// <summary>贴图旋转（与 <see cref="DirectionRadians"/> 分离；对齐 DR <c>image_angle</c>）。</summary>
    internal float VisualRotationRadians { get; set; }

    internal required float SpinSpeedRadians { get; init; }

    internal float VisualScaleX { get; set; }

    internal float VisualScaleY { get; set; }

    internal required float InitialVisualScaleX { get; init; }

    internal required float InitialVisualScaleY { get; init; }

    internal required float TargetVisualScaleX { get; init; }

    internal required float TargetVisualScaleY { get; init; }

    internal required float ScaleLerpSeconds { get; init; }

    internal float ScaleLerpElapsed { get; set; }

    internal float MaskAlpha { get; set; } = 0.75f;

    internal required float FadeMarginPx { get; init; }

    internal required float OffScreenMarginPx { get; init; }
}
