using Godot;

namespace BBT_STR.Combat;

/// <summary>缩小光波弧段顶点（<see cref="Line2D"/>，避免 mod 程序集 _Draw 桥接崩溃）。</summary>
internal static class DanmakuShrinkWaveVisual
{
    /// <summary>弧张角（弧度）；越大弧越长。与 <see cref="DanmakuShrinkWaveBullet.DefaultArcRadius"/> 共同决定弧长。</summary>
    internal const float ArcSpanRadians = Mathf.Pi * 0.75f;

    internal const int SegmentCount = 20;

    private const float LineWidth = 2.5f;

    internal static Line2D CreateArcNode()
    {
        return new Line2D
        {
            Name = "Arc",
            DefaultColor = Colors.White,
            Width = LineWidth,
            Antialiased = true,
            JointMode = Line2D.LineJointMode.Round,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
        };
    }

    internal static void SyncArcNode(Line2D line, IReadOnlyList<Vector2> localPoints, float alpha = 1f)
    {
        if (localPoints.Count == 0)
        {
            line.Points = [];
            return;
        }

        var points = new Vector2[localPoints.Count];
        for (var i = 0; i < localPoints.Count; i++)
            points[i] = localPoints[i];

        line.Points = points;
        line.DefaultColor = new Color(1f, 1f, 1f, Mathf.Clamp(alpha, 0f, 1f));
    }

    internal static void BuildWorldArc(
        Vector2 center,
        float arcRadius,
        float facingRadians,
        List<DanmakuShrinkWaveSegment> segments,
        Vector2 velocity)
    {
        segments.Clear();

        var radius = Mathf.Max(4f, arcRadius);
        var start = facingRadians - ArcSpanRadians * 0.5f;
        var end = facingRadians + ArcSpanRadians * 0.5f;

        for (var i = 0; i <= SegmentCount; i++)
        {
            var t = (float)i / SegmentCount;
            var angle = Mathf.Lerp(start, end, t);
            segments.Add(new DanmakuShrinkWaveSegment
            {
                Position = center + Vector2.FromAngle(angle) * radius,
                Velocity = velocity,
            });
        }
    }
}
