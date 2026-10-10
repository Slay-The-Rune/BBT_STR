using Godot;

namespace BBT_STR.Combat;

/// <summary>绕中心旋转的矩形与 AABB 碰撞（SAT）。</summary>
internal static class DanmakuRotatedHitbox
{
    internal static Vector2 GetCenterTopLeftPosition(Vector2 topLeft, Vector2 size) =>
        topLeft + size * 0.5f;

    internal static Rect2 GetEnclosingAabb(Vector2 center, Vector2 size, float rotationRadians)
    {
        var half = size * 0.5f;
        var cos = Mathf.Cos(rotationRadians);
        var sin = Mathf.Sin(rotationRadians);
        var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);

        foreach (var local in GetLocalCorners(half))
        {
            var world = center + Rotate(local, cos, sin);
            min.X = Mathf.Min(min.X, world.X);
            min.Y = Mathf.Min(min.Y, world.Y);
            max.X = Mathf.Max(max.X, world.X);
            max.Y = Mathf.Max(max.Y, world.Y);
        }

        return new Rect2(min, max - min);
    }

    internal static bool IntersectsAabb(
        Vector2 center,
        Vector2 size,
        float rotationRadians,
        Rect2 aabb)
    {
        var half = size * 0.5f;
        var cos = Mathf.Cos(rotationRadians);
        var sin = Mathf.Sin(rotationRadians);

        Span<Vector2> obbCorners = stackalloc Vector2[4];
        FillObbCorners(center, half, cos, sin, obbCorners);

        Span<Vector2> aabbCorners = stackalloc Vector2[4];
        FillAabbCorners(aabb, aabbCorners);

        Span<Vector2> axes = stackalloc Vector2[4];
        axes[0] = new Vector2(cos, sin);
        axes[1] = new Vector2(-sin, cos);
        axes[2] = Vector2.Right;
        axes[3] = Vector2.Down;

        for (var i = 0; i < axes.Length; i++)
        {
            var axis = axes[i];
            if (axis.LengthSquared() <= 0.0001f)
                continue;

            axis = axis.Normalized();
            Project(obbCorners, axis, out var obbMin, out var obbMax);
            Project(aabbCorners, axis, out var aabbMin, out var aabbMax);

            if (obbMax < aabbMin || aabbMax < obbMin)
                return false;
        }

        return true;
    }

    private static void FillObbCorners(
        Vector2 center,
        Vector2 half,
        float cos,
        float sin,
        Span<Vector2> corners)
    {
        var index = 0;
        foreach (var local in GetLocalCorners(half))
            corners[index++] = center + Rotate(local, cos, sin);
    }

    private static void FillAabbCorners(Rect2 rect, Span<Vector2> corners)
    {
        var end = rect.End;
        corners[0] = rect.Position;
        corners[1] = new Vector2(end.X, rect.Position.Y);
        corners[2] = end;
        corners[3] = new Vector2(rect.Position.X, end.Y);
    }

    private static IEnumerable<Vector2> GetLocalCorners(Vector2 half)
    {
        yield return new Vector2(-half.X, -half.Y);
        yield return new Vector2(half.X, -half.Y);
        yield return new Vector2(half.X, half.Y);
        yield return new Vector2(-half.X, half.Y);
    }

    private static Vector2 Rotate(Vector2 local, float cos, float sin) =>
        new(local.X * cos - local.Y * sin, local.X * sin + local.Y * cos);

    private static void Project(ReadOnlySpan<Vector2> points, Vector2 axis, out float min, out float max)
    {
        min = float.PositiveInfinity;
        max = float.NegativeInfinity;

        for (var i = 0; i < points.Length; i++)
        {
            var projection = points[i].Dot(axis);
            min = Mathf.Min(min, projection);
            max = Mathf.Max(max, projection);
        }
    }
}
