using Godot;

namespace BBT_STR.Combat;

/// <summary>GM <c>lengthdir_*</c> / 斩线三角几何（Y 向下，角度 CCW 自 +X，单位度）。</summary>
internal static class DanmakuRotatingSlashMath
{
    /// <summary>
    /// 半长。DR 原版 640；弹场相对视口更小，拉到 1100 才能像截图那样扫过大半屏。
    /// </summary>
    internal const float HalfLengthPx = 1100f;

    internal static Vector2 LengthDir(float length, float degrees)
    {
        var rad = Mathf.DegToRad(degrees);
        return new Vector2(Mathf.Cos(rad) * length, Mathf.Sin(rad) * length);
    }

    /// <summary>
    /// 刀光三角三顶点（世界/局部同一坐标系）。
    /// <paramref name="slashDirPositive"/> 对应 GML <c>slashdir</c> 非 0 分支（尖端随 α 回缩）。
    /// </summary>
    internal static void GetTrianglePoints(
        Vector2 origin,
        float directionDegrees,
        float width,
        float imageAlpha,
        bool slashDirPositive,
        out Vector2 p0,
        out Vector2 p1,
        out Vector2 p2)
    {
        var hx = LengthDir(HalfLengthPx, directionDegrees);
        var hyOff = LengthDir(width, directionDegrees + 90f);
        var a = Mathf.Clamp(imageAlpha, 0f, 1f);

        if (slashDirPositive)
        {
            p0 = origin - hx * a;
            p1 = origin + hx + hyOff;
            p2 = origin + hx - hyOff;
        }
        else
        {
            p0 = origin + hx * a;
            p1 = origin - hx + hyOff;
            p2 = origin - hx - hyOff;
        }
    }

    /// <summary>刀光颜色：α→0 时由红变粉白 <c>rgb(255,(1-α)*255,(1-α)*255)</c>。</summary>
    internal static Color SlashColor(float imageAlpha)
    {
        var a = Mathf.Clamp(imageAlpha, 0f, 1f);
        var gb = 1f - a;
        return new Color(1f, gb, gb, 1f);
    }

    /// <summary>点到有限带宽斩线的碰撞（活动段随 α 缩短）。</summary>
    internal static bool TouchesPoint(
        Vector2 origin,
        float directionDegrees,
        float halfWidth,
        float imageAlpha,
        Vector2 point)
    {
        if (halfWidth <= 0.01f || imageAlpha <= 0.01f)
            return false;

        var along = LengthDir(1f, directionDegrees);
        var delta = point - origin;
        var proj = delta.Dot(along);
        var maxAlong = HalfLengthPx * Mathf.Clamp(imageAlpha, 0.05f, 1f);
        if (proj < -maxAlong || proj > HalfLengthPx)
            return false;

        var lateral = (delta - along * proj).Length();
        return lateral <= halfWidth;
    }

    /// <summary>
    /// 矩形与有限带宽斩线相交（沿/法向 AABB 投影重叠）。
    /// 用于 grazemask：任意重叠即擦弹，而非仅测中心点。
    /// </summary>
    internal static bool TouchesRect(
        Vector2 origin,
        float directionDegrees,
        float halfWidth,
        float imageAlpha,
        Rect2 rect)
    {
        if (halfWidth <= 0.01f || imageAlpha <= 0.01f || rect.Size.X <= 0f || rect.Size.Y <= 0f)
            return false;

        var along = LengthDir(1f, directionDegrees);
        var lateral = LengthDir(1f, directionDegrees + 90f);
        var maxAlong = HalfLengthPx * Mathf.Clamp(imageAlpha, 0.05f, 1f);

        var minAlong = float.MaxValue;
        var maxAlongRect = float.MinValue;
        var minLat = float.MaxValue;
        var maxLat = float.MinValue;

        Span<Vector2> corners =
        [
            rect.Position,
            rect.Position + new Vector2(rect.Size.X, 0f),
            rect.Position + new Vector2(0f, rect.Size.Y),
            rect.Position + rect.Size,
        ];

        foreach (var corner in corners)
        {
            var delta = corner - origin;
            var a = delta.Dot(along);
            var l = delta.Dot(lateral);
            minAlong = Mathf.Min(minAlong, a);
            maxAlongRect = Mathf.Max(maxAlongRect, a);
            minLat = Mathf.Min(minLat, l);
            maxLat = Mathf.Max(maxLat, l);
        }

        if (maxAlongRect < -maxAlong || minAlong > HalfLengthPx)
            return false;

        return maxLat >= -halfWidth && minLat <= halfWidth;
    }
}
