namespace BBT_STR.Combat.Patterns;

/// <summary>方向表示冲撞者所在方位；每个数组是一组「全部闪白，再全部冲撞」。</summary>
internal static class DanmakuFogmogChargeSequence
{
    internal enum Direction { Up, UpRight, Right, DownRight, Down, DownLeft, Left, UpLeft }

    internal readonly record struct Beat(Direction From, bool Feint = false);

    // d=1 的「左上/-左」中，斜线后的连字符仅为分隔符，没有额外一步。
    private static readonly Beat[][] Difficulty1 =
    [
        [new(Direction.Up), new(Direction.Down), new(Direction.UpRight), new(Direction.UpLeft)],
        [new(Direction.Left), new(Direction.DownLeft)],
    ];

    private static readonly Beat[][] Difficulty2 =
    [
        [new(Direction.DownLeft), new(Direction.DownLeft), new(Direction.DownRight)],
        [new(Direction.UpRight), new(Direction.Right), new(Direction.UpLeft), new(Direction.DownRight)],
        [new(Direction.UpLeft), new(Direction.Left)],
    ];

    private static readonly Beat[][] Difficulty3 =
    [
        [new(Direction.DownLeft)],
        [new(Direction.Left)],
        [new(Direction.Up)],
        [new(Direction.Down)],
        [new(Direction.Up)],
        [new(Direction.Down), new(Direction.UpRight), new(Direction.UpLeft)],
        [new(Direction.UpLeft, Feint: true), new(Direction.DownRight)],
    ];

    internal static IReadOnlyList<Beat[]> ForDifficulty(int difficulty) => difficulty switch
    {
        1 => Difficulty1,
        2 => Difficulty2,
        3 => Difficulty3,
        _ => throw new ArgumentOutOfRangeException(nameof(difficulty)),
    };

    // 三档共用尺寸、预告和冲撞表现；仅方向序列和 d=3 假动作不同。
    internal static bool UsesPolishedPresentation(int difficulty) => difficulty is >= 1 and <= 3;
    internal static float IntervalSeconds(int difficulty) => UsesPolishedPresentation(difficulty) ? 0.7f : 0.2f;
    internal static float FlashSeconds(int difficulty) => UsesPolishedPresentation(difficulty) ? 0.28f : 0.12f;
    internal const float FeintIntervalSeconds = 0.1f;
}
