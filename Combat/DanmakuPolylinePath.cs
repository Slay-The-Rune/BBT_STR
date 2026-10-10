using Godot;

namespace BBT_STR.Combat;

/// <summary>折线路径采样（甲虫沿灵魂轨迹行进）。</summary>
internal static class DanmakuPolylinePath
{
    internal static float GetLength(IReadOnlyList<Vector2> points)
    {
        if (points.Count < 2)
            return 0f;

        var length = 0f;
        for (var i = 1; i < points.Count; i++)
            length += points[i - 1].DistanceTo(points[i]);

        return length;
    }

    internal static Vector2 Sample(IReadOnlyList<Vector2> points, float distance)
    {
        if (points.Count == 0)
            return Vector2.Zero;

        if (points.Count == 1 || distance <= 0f)
            return points[0];

        var remaining = distance;
        for (var i = 1; i < points.Count; i++)
        {
            var segment = points[i - 1];
            var next = points[i];
            var segmentLength = segment.DistanceTo(next);
            if (segmentLength <= 0.0001f)
                continue;

            if (remaining <= segmentLength)
                return segment.Lerp(next, remaining / segmentLength);

            remaining -= segmentLength;
        }

        return points[^1];
    }

    internal static Vector2 SampleTangent(IReadOnlyList<Vector2> points, float distance, float sampleOffset = 2f)
    {
        if (points.Count < 2)
            return Vector2.Right;

        var before = Sample(points, distance - sampleOffset);
        var after = Sample(points, distance + sampleOffset);
        var tangent = after - before;
        return tangent.LengthSquared() > 0.0001f ? tangent.Normalized() : Vector2.Right;
    }
}
