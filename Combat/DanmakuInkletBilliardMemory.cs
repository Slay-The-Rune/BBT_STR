using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// 两只墨宝的台球桌跨回合记忆。战斗开始时清掉；中间如果不再是两只，也清掉。
/// </summary>
internal static class DanmakuInkletBilliardMemory
{
    internal readonly struct BallSnap
    {
        internal bool Cue { get; init; }

        internal int Number { get; init; }

        internal Vector2 Center { get; init; }

        internal bool Sunk { get; init; }
    }

    private static BallSnap[]? _balls;

    internal static bool HasLayout => _balls != null;

    internal static Vector2 OuterSize { get; private set; }

    internal static void Clear()
    {
        _balls = null;
        OuterSize = default;
    }

    internal static void Remember(Vector2 outer, IReadOnlyList<DanmakuBullet> balls)
    {
        var snaps = new List<BallSnap>(balls.Count);
        var anyObject = false;
        foreach (var ball in balls)
        {
            if (ball.InkletRuntime is not { Kind: DanmakuInkletBallKind.Billiard } runtime)
                continue;

            var sunk = runtime.Sunk || ball.Consumed;
            if (!runtime.Cue && !sunk)
                anyObject = true;

            snaps.Add(new BallSnap
            {
                Cue = runtime.Cue,
                Number = runtime.Number,
                Center = runtime.Center,
                Sunk = sunk,
            });
        }

        if (!anyObject)
        {
            Clear();
            return;
        }

        OuterSize = outer;
        _balls = snaps.ToArray();
    }

    internal static bool TryGet(out Vector2 outer, out BallSnap[] balls)
    {
        if (_balls == null)
        {
            outer = default;
            balls = [];
            return false;
        }

        outer = OuterSize;
        balls = _balls;
        return true;
    }
}
