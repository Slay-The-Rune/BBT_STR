using Godot;
using NumericsVector2 = System.Numerics.Vector2;

namespace BBT_STR.Combat.Patterns;

/// <summary>仪式兽加权顶点的采样与碰撞计算。缓冲区由调用方复用。</summary>
internal static class DanmakuCeremonialBeastGeometry
{
    internal static Rect2 Sample(
        Transform2D transform, ReadOnlySpan<float> boneMatrix, Span<Vector2> sourceVertices, Span<Vector2> vertices)
    {
        var starts = DanmakuCeremonialBeastHitShape.VertexStart;
        var infBone = DanmakuCeremonialBeastHitShape.InfluenceBone;
        var xyw = DanmakuCeremonialBeastHitShape.InfluenceXyw;
        for (var v = 0; v < sourceVertices.Length; v++)
        {
            var sx = 0f;
            var sy = 0f;
            for (var k = starts[v]; k < starts[v + 1]; k++)
            {
                var o = infBone[k] * 6;
                var lx = xyw[k * 3];
                var ly = xyw[k * 3 + 1];
                var w = xyw[k * 3 + 2];
                sx += w * (boneMatrix[o] * lx + boneMatrix[o + 1] * ly + boneMatrix[o + 4]);
                sy += w * (boneMatrix[o + 2] * lx + boneMatrix[o + 3] * ly + boneMatrix[o + 5]);
            }

            // spine-godot 启动时 Bone::setYDown(true)：骨骼世界矩阵本来就是 Y 朝下的 SpineSprite 本地坐标，不能再翻。
            sourceVertices[v] = transform * new Vector2(sx, sy);
        }

        // 判定块顶点：蒙皮在源三角形内是线性的，按重心坐标插值就是精确位置。
        var src = DanmakuCeremonialBeastHitShape.SourceTriangles;
        var pieceSource = DanmakuCeremonialBeastHitShape.PieceSource;
        var bary = DanmakuCeremonialBeastHitShape.PieceBary;
        // 用 SIMD 同时累积两个坐标轴的最小值和最大值。
        var min = new NumericsVector2(float.MaxValue);
        var max = new NumericsVector2(float.MinValue);
        for (var v = 0; v < vertices.Length; v++)
        {
            var t = pieceSource[v] * 3;
            var a = sourceVertices[src[t]];
            var b1 = bary[v * 2];
            var b2 = bary[v * 2 + 1];
            var p = a + b1 * (sourceVertices[src[t + 1]] - a) + b2 * (sourceVertices[src[t + 2]] - a);
            vertices[v] = p;
            var point = new NumericsVector2(p.X, p.Y);
            min = NumericsVector2.Min(min, point);
            max = NumericsVector2.Max(max, point);
        }

        return new Rect2(min.X, min.Y, max.X - min.X, max.Y - min.Y);
    }

    internal static bool Overlaps(ReadOnlySpan<Vector2> vertices, Rect2 rect, out int tested)
    {
        tested = 0;
        var tris = DanmakuCeremonialBeastHitShape.Triangles;
        for (var i = 0; i + 2 < tris.Length; i += 3)
        {
            var a = vertices[tris[i]];
            var b = vertices[tris[i + 1]];
            var c = vertices[tris[i + 2]];
            if (Mathf.Max(a.X, Mathf.Max(b.X, c.X)) < rect.Position.X
                || Mathf.Min(a.X, Mathf.Min(b.X, c.X)) > rect.End.X
                || Mathf.Max(a.Y, Mathf.Max(b.Y, c.Y)) < rect.Position.Y
                || Mathf.Min(a.Y, Mathf.Min(b.Y, c.Y)) > rect.End.Y)
                continue;

            tested++;
            if (TriangleOverlapsRect(a, b, c, rect))
                return true;
        }

        return false;
    }

    /// <summary>三角形对轴对齐矩形的分离轴测试：两条坐标轴加三条边的法线。</summary>
    private static bool TriangleOverlapsRect(Vector2 a, Vector2 b, Vector2 c, Rect2 rect)
    {
        if (Mathf.Max(a.X, Mathf.Max(b.X, c.X)) < rect.Position.X
            || Mathf.Min(a.X, Mathf.Min(b.X, c.X)) > rect.End.X
            || Mathf.Max(a.Y, Mathf.Max(b.Y, c.Y)) < rect.Position.Y
            || Mathf.Min(a.Y, Mathf.Min(b.Y, c.Y)) > rect.End.Y)
            return false;

        return !SeparatedByEdge(a, b, c, rect) && !SeparatedByEdge(b, c, a, rect) && !SeparatedByEdge(c, a, b, rect);
    }

    private static bool SeparatedByEdge(Vector2 p, Vector2 q, Vector2 other, Rect2 rect)
    {
        var n = new Vector2(q.Y - p.Y, p.X - q.X);
        if (n.LengthSquared() < 1e-6f)
            return false;

        var triSide = n.Dot(other - p);
        var r0 = n.Dot(rect.Position - p);
        var r1 = n.Dot(new Vector2(rect.End.X, rect.Position.Y) - p);
        var r2 = n.Dot(rect.End - p);
        var r3 = n.Dot(new Vector2(rect.Position.X, rect.End.Y) - p);
        var rMin = Mathf.Min(Mathf.Min(r0, r1), Mathf.Min(r2, r3));
        var rMax = Mathf.Max(Mathf.Max(r0, r1), Mathf.Max(r2, r3));
        return triSide >= 0f ? rMax < 0f : rMin > 0f;
    }
}
