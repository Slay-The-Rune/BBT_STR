namespace BBT_STR.Combat;

/// <summary>
/// 墨宝弹幕可调常量（规格第 4 节，以及 0.6 / id=30 会用到的外观时间）。
/// 凝视相关常量先落在这里，供以后 <c>id=32</c> 复用；本招不用。
/// </summary>
internal static class DanmakuInkletConstants
{
    internal const int FollowHitDamage = 1;

    /// <summary>墨渍内惯性系数。松开方向后约每秒衰减到 e^−3 ≈ 5%。</summary>
    internal const float SlipK = 3f;

    internal const float SlipExitK = 12f;

    internal const float SlipExitTime = 0.15f;

    internal const float InkAlpha = 0.55f;

    internal const float GazeDarkAlpha = 0.6f;

    internal const float GazeSecondDelay = 0.5f;

    internal const float GazeEndSolo = 5.6f;

    internal const float GazeEndMax = 6.1f;

    /// <summary>墨渍生成缩放 0→1 的时长。</summary>
    internal const float PuddleAppearSeconds = 0.12f;

    /// <summary>寿命末尾不透明度降到 0 的时长；渐隐期间仍然打滑。</summary>
    internal const float PuddleFadeSeconds = 0.3f;

    /// <summary>贴地扁椭圆：<c>ry = rx × 0.45</c>。</summary>
    internal const float PuddleRyOverRx = 0.45f;

    internal static readonly Godot.Color InkColor = new("1A1A24");

    internal static readonly Godot.Color PetalColor = new("B8B8C8");
}
