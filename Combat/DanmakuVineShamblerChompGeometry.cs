using System.Collections.Generic;
using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// 大啃的多边形：只替换朝向嘴的那一段边界，换成不均匀锯齿。
/// 无限切线会误伤旋转后的凹角，所以只动包含最靠嘴顶点的那一条链。
/// </summary>
internal static class DanmakuVineShamblerChompGeometry
{
    internal readonly struct BitePlan
    {
        internal Vector2[] Kept { get; init; }

        internal Vector2[] Chunk { get; init; }
    }

    internal static bool TryPlanBite(IReadOnlyList<Vector2> polygon, Vector2 corePoint, int biteIndex, out BitePlan plan)
    {
        plan = default;
        if (polygon.Count < 3)
            return false;

        var origin = Vector2.Zero;
        var axis = Vector2.Right;
        var lateral = Vector2.Down;
        var axisMax = float.NegativeInfinity;
        var axisMin = float.PositiveInfinity;
        var latMin = float.PositiveInfinity;
        var latMax = float.NegativeInfinity;
        for (var i = 0; i < polygon.Count; i++)
        {
            var av = AxisOf(polygon[i], origin, axis);
            var lv = LatOf(polygon[i], origin, lateral);
            axisMax = Mathf.Max(axisMax, av);
            axisMin = Mathf.Min(axisMin, av);
            latMin = Mathf.Min(latMin, lv);
            latMax = Mathf.Max(latMax, lv);
        }

        var extent = axisMax - axisMin;
        var depth = Mathf.Clamp(
            extent * DanmakuVineShamblerChompConstants.BiteDepthRatio,
            DanmakuVineShamblerChompConstants.BiteDepthMinPx,
            DanmakuVineShamblerChompConstants.BiteDepthMaxPx);
        var centerAxis = AxisOf(corePoint, origin, axis);
        var amp = DanmakuVineShamblerChompConstants.JaggedAmplitudePx;
        var core = DanmakuVineShamblerChompConstants.CoreKeepPx;
        if (axisMax - depth - amp < centerAxis + core)
            depth = Mathf.Max(20f, axisMax - amp - (centerAxis + core));

        var pad = (latMax - latMin) * 0.08f + 16f;
        var samples = BuildSamples(latMin - pad, latMax + pad, axisMax - depth, amp, biteIndex);
        var deepest = float.PositiveInfinity;
        for (var i = 0; i < samples.Count; i++)
            deepest = Mathf.Min(deepest, samples[i].Axis);
        if (deepest < centerAxis + core)
        {
            var shift = centerAxis + core - deepest;
            for (var i = 0; i < samples.Count; i++)
                samples[i] = new Sample(samples[i].Lat, samples[i].Axis + shift);
        }

        var (kept, chunk) = ReplaceMouth(polygon, origin, axis, lateral, samples);
        if (kept.Length < 3 || chunk.Length < 3 || !ContainsPoint(kept, corePoint))
            return false;

        plan = new BitePlan { Kept = kept, Chunk = chunk };
        return true;
    }

    internal static Vector2[] RotateAround(IReadOnlyList<Vector2> polygon, Vector2 center, float ccwRadians)
    {
        var result = new Vector2[polygon.Count];
        for (var i = 0; i < polygon.Count; i++)
        {
            var offset = polygon[i] - center;
            result[i] = center + offset.Rotated(-ccwRadians);
        }

        return result;
    }

    internal static Rect2 BoundsOf(IReadOnlyList<Vector2> polygon)
    {
        var min = polygon[0];
        var max = polygon[0];
        for (var i = 1; i < polygon.Count; i++)
        {
            var point = polygon[i];
            min = new Vector2(Mathf.Min(min.X, point.X), Mathf.Min(min.Y, point.Y));
            max = new Vector2(Mathf.Max(max.X, point.X), Mathf.Max(max.Y, point.Y));
        }

        return new Rect2(min, max - min);
    }

    internal static Vector2 Centroid(IReadOnlyList<Vector2> polygon)
    {
        var sum = Vector2.Zero;
        for (var i = 0; i < polygon.Count; i++)
            sum += polygon[i];
        return sum / Mathf.Max(1f, polygon.Count);
    }

    internal static Vector2 SafeInteriorPoint(IReadOnlyList<Vector2> polygon, Vector2 fallback)
    {
        var centroid = Centroid(polygon);
        if (ContainsPoint(polygon, centroid))
            return centroid;
        if (ContainsPoint(polygon, fallback))
            return fallback;
        return centroid;
    }

    internal static Vector2[] GameplayInset(IReadOnlyList<Vector2> polygon, float amount, Vector2 corePoint)
    {
        if (amount <= 0f || polygon.Count < 3)
            return Copy(polygon);

        var inset = new Vector2[polygon.Count];
        var n = polygon.Count;
        for (var i = 0; i < n; i++)
        {
            var previous = InwardNormal(polygon, Mod(i - 1, n));
            var next = InwardNormal(polygon, i);
            var average = previous + next;
            average = average.LengthSquared() < 0.0001f ? next : average.Normalized();
            inset[i] = polygon[i] + average * amount;
        }

        if (!ContainsPoint(inset, corePoint))
            return Copy(polygon);

        return inset;
    }

    internal static bool ContainsPoint(IReadOnlyList<Vector2> polygon, Vector2 point)
    {
        var inside = false;
        var n = polygon.Count;
        for (var i = 0; i < n; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % n];
            if ((a.Y > point.Y) != (b.Y > point.Y)
                && point.X < (b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y + 0.0000001f) + a.X)
                inside = !inside;
        }

        return inside;
    }

    internal static bool TryPushRectInside(IReadOnlyList<Vector2> polygon, Rect2 rect, out Vector2 delta, out Vector2 inward)
    {
        delta = Vector2.Zero;
        inward = Vector2.Zero;
        if (polygon.Count < 3 || IsRectComfortablyInside(polygon, rect))
            return false;

        var center = rect.GetCenter();
        if (!ContainsPoint(polygon, center))
        {
            if (!TryClosestBoundary(polygon, center, out var point, out inward))
                return false;

            var half = Mathf.Abs(inward.X) * rect.Size.X * 0.5f + Mathf.Abs(inward.Y) * rect.Size.Y * 0.5f;
            delta = point + inward * (half + 0.65f) - center;
            return delta.LengthSquared() > 0.04f;
        }

        var worst = 0f;
        foreach (var corner in Corners(rect))
        {
            if (ContainsPoint(polygon, corner))
                continue;
            if (!TryClosestBoundary(polygon, corner, out var point, out var normal))
                continue;

            var correction = point + normal * 0.65f - corner;
            var score = correction.LengthSquared();
            if (score <= worst)
                continue;

            worst = score;
            delta = correction;
            inward = normal;
        }

        return worst > 0.04f;
    }

    internal static bool IsRestingOnFloor(IReadOnlyList<Vector2> polygon, Rect2 rect, float distance)
    {
        var probe = new Rect2(rect.Position, new Vector2(rect.Size.X, rect.Size.Y + distance));
        return HitsFilteredEdge(polygon, probe, floor: true);
    }

    internal static bool IsAgainstWall(IReadOnlyList<Vector2> polygon, Rect2 rect, int direction, float distance)
    {
        if (direction == 0)
            return false;

        var probe = direction > 0
            ? new Rect2(rect.Position, new Vector2(rect.Size.X + distance, rect.Size.Y))
            : new Rect2(new Vector2(rect.Position.X - distance, rect.Position.Y), new Vector2(rect.Size.X + distance, rect.Size.Y));
        return HitsFilteredEdge(polygon, probe, floor: false, direction: direction);
    }

    internal static bool RectOverlapsPolygon(Rect2 rect, IReadOnlyList<Vector2> polygon)
    {
        if (polygon.Count < 3)
            return false;

        foreach (var corner in Corners(rect))
        {
            if (ContainsPoint(polygon, corner))
                return true;
        }

        for (var i = 0; i < polygon.Count; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Count];
            if (rect.HasPoint(a) || SegmentIntersectsRect(a, b, rect))
                return true;
        }

        return false;
    }

    internal static Vector2 RayToRectBoundary(Vector2 center, Vector2 point, Rect2 rect)
    {
        var direction = point - center;
        if (direction.LengthSquared() < 1f)
            return point;

        direction = direction.Normalized();
        var best = float.MaxValue;
        if (Mathf.Abs(direction.X) > 0.0001f)
        {
            Consider(rect.Position.X, horizontal: true);
            Consider(rect.End.X, horizontal: true);
        }

        if (Mathf.Abs(direction.Y) > 0.0001f)
        {
            Consider(rect.Position.Y, horizontal: false);
            Consider(rect.End.Y, horizontal: false);
        }

        if (best == float.MaxValue)
            return point;

        return center + direction * best;

        void Consider(float edge, bool horizontal)
        {
            var t = horizontal
                ? (edge - center.X) / direction.X
                : (edge - center.Y) / direction.Y;
            if (t <= 0f)
                return;

            var hit = center + direction * t;
            if (horizontal)
            {
                if (hit.Y < rect.Position.Y - 0.5f || hit.Y > rect.End.Y + 0.5f)
                    return;
            }
            else if (hit.X < rect.Position.X - 0.5f || hit.X > rect.End.X + 0.5f)
            {
                return;
            }

            best = Mathf.Min(best, t);
        }
    }

    private static bool HitsFilteredEdge(IReadOnlyList<Vector2> polygon, Rect2 probe, bool floor, int direction = 0)
    {
        for (var i = 0; i < polygon.Count; i++)
        {
            var normal = InwardNormal(polygon, i);
            if (floor)
            {
                if (normal.Y > -0.55f)
                    continue;
            }
            else if (direction > 0)
            {
                if (normal.X > -0.55f)
                    continue;
            }
            else if (normal.X < 0.55f)
            {
                continue;
            }

            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Count];
            if (SegmentIntersectsRect(a, b, probe))
                return true;
        }

        return false;
    }

    private static bool IsRectComfortablyInside(IReadOnlyList<Vector2> polygon, Rect2 rect)
    {
        foreach (var corner in Corners(rect))
        {
            if (ContainsPoint(polygon, corner))
                continue;
            if (!TryClosestBoundary(polygon, corner, out var point, out _))
                return false;
            if (corner.DistanceSquaredTo(point) > 0.2f)
                return false;
        }

        for (var i = 0; i < polygon.Count; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Count];
            if (rect.HasPoint(a) || SegmentIntersectsRect(a, b, rect))
                return false;
        }

        return true;
    }

    private static bool TryClosestBoundary(IReadOnlyList<Vector2> polygon, Vector2 point, out Vector2 closest, out Vector2 inward)
    {
        closest = point;
        inward = Vector2.Zero;
        var best = float.MaxValue;
        var found = false;
        for (var i = 0; i < polygon.Count; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Count];
            var candidate = ClosestOnSegment(point, a, b);
            var score = point.DistanceSquaredTo(candidate);
            if (score >= best)
                continue;

            best = score;
            closest = candidate;
            inward = InwardNormal(polygon, i);
            found = true;
        }

        return found;
    }

    private static Vector2 InwardNormal(IReadOnlyList<Vector2> polygon, int edgeIndex)
    {
        var a = polygon[edgeIndex];
        var b = polygon[(edgeIndex + 1) % polygon.Count];
        var tangent = b - a;
        if (tangent.LengthSquared() < 0.0001f)
            return Vector2.Zero;

        tangent = tangent.Normalized();
        var normal = new Vector2(-tangent.Y, tangent.X);
        var mid = (a + b) * 0.5f;
        if (!ContainsPoint(polygon, mid + normal * 1.5f))
            normal = -normal;
        return normal;
    }

    private static (Vector2[] Kept, Vector2[] Chunk) ReplaceMouth(
        IReadOnlyList<Vector2> polygon,
        Vector2 origin,
        Vector2 axis,
        Vector2 lateral,
        List<Sample> samples)
    {
        var graph = Graph(origin, axis, lateral, samples);
        var n = polygon.Count;
        var maxIndex = 0;
        var maxAxis = float.NegativeInfinity;
        for (var i = 0; i < n; i++)
        {
            var av = AxisOf(polygon[i], origin, axis);
            if (av <= maxAxis)
                continue;
            maxAxis = av;
            maxIndex = i;
        }

        bool IsMouth(Vector2 point) => !OnKeepSide(point, origin, axis, lateral, samples);
        if (!IsMouth(polygon[maxIndex]))
            return (Copy(polygon), []);

        var start = maxIndex;
        var guard = 0;
        while (IsMouth(polygon[Mod(start - 1, n)]) && guard < n)
        {
            start = Mod(start - 1, n);
            guard++;
        }

        if (guard >= n)
            return (Copy(polygon), []);

        var end = maxIndex;
        guard = 0;
        while (IsMouth(polygon[Mod(end + 1, n)]) && guard < n)
        {
            end = Mod(end + 1, n);
            guard++;
        }

        var enterPoint = FirstCrossing(polygon[Mod(start - 1, n)], polygon[start], graph) ?? polygon[start];
        var exitPoint = FirstCrossing(polygon[end], polygon[Mod(end + 1, n)], graph) ?? polygon[end];

        var kept = new List<Vector2> { exitPoint };
        var cursor = Mod(end + 1, n);
        var stop = Mod(start - 1, n);
        guard = 0;
        while (guard <= n)
        {
            kept.Add(polygon[cursor]);
            if (cursor == stop)
                break;
            cursor = Mod(cursor + 1, n);
            guard++;
        }

        kept.Add(enterPoint);
        AppendGraph(kept, enterPoint, exitPoint, origin, axis, lateral, samples);

        var chunk = new List<Vector2> { enterPoint };
        cursor = start;
        guard = 0;
        while (guard <= n)
        {
            chunk.Add(polygon[cursor]);
            if (cursor == end)
                break;
            cursor = Mod(cursor + 1, n);
            guard++;
        }

        chunk.Add(exitPoint);
        AppendGraph(chunk, exitPoint, enterPoint, origin, axis, lateral, samples);
        return (Dedupe(kept), Dedupe(chunk));
    }

    private static void AppendGraph(
        List<Vector2> output,
        Vector2 from,
        Vector2 to,
        Vector2 origin,
        Vector2 axis,
        Vector2 lateral,
        List<Sample> samples)
    {
        var fromLat = LatOf(from, origin, lateral);
        var toLat = LatOf(to, origin, lateral);
        var mids = new List<float>();
        for (var i = 0; i < samples.Count; i++)
        {
            var lat = samples[i].Lat;
            var between = fromLat < toLat
                ? fromLat + 0.2f < lat && lat < toLat - 0.2f
                : toLat + 0.2f < lat && lat < fromLat - 0.2f;
            if (between)
                mids.Add(lat);
        }

        if (toLat < fromLat)
            mids.Reverse();

        for (var i = 0; i < mids.Count; i++)
        {
            var lat = mids[i];
            output.Add(FromBite(origin, axis, lateral, LimitAt(samples, lat), lat));
        }
    }

    private static Vector2? FirstCrossing(Vector2 a, Vector2 b, List<Vector2> graph)
    {
        var bestT = float.MaxValue;
        Vector2? best = null;
        for (var i = 0; i < graph.Count - 1; i++)
        {
            if (!TrySegmentHit(a, b, graph[i], graph[i + 1], out var t, out var point))
                continue;
            if (t <= 0.001f || t >= 0.999f || t >= bestT)
                continue;
            bestT = t;
            best = point;
        }

        return best;
    }

    private static List<Sample> BuildSamples(float latMin, float latMax, float baseAxis, float amplitude, int biteIndex)
    {
        var count = DanmakuVineShamblerChompConstants.JaggedSamples;
        var samples = new List<Sample>(count);
        for (var i = 0; i < count; i++)
        {
            var t = i / (float)(count - 1);
            var lat = Mathf.Lerp(latMin, latMax, t);
            var wave = Mathf.Sin(t * Mathf.Pi * 3f + biteIndex) * 0.45f
                + Mathf.Sin(t * Mathf.Pi * 7f + biteIndex * 1.7f) * 0.35f
                + Mathf.Sin(t * Mathf.Pi * 11f + biteIndex * 0.4f) * 0.2f;
            var tooth = (((biteIndex * 17 + i * 13) % 7) / 6f - 0.5f) * 2f;
            samples.Add(new Sample(lat, baseAxis + (wave * 0.65f + tooth * 0.35f) * amplitude));
        }

        return samples;
    }

    private static bool OnKeepSide(Vector2 point, Vector2 origin, Vector2 axis, Vector2 lateral, List<Sample> samples) =>
        AxisOf(point, origin, axis) <= LimitAt(samples, LatOf(point, origin, lateral)) + 0.05f;

    private static float LimitAt(List<Sample> samples, float lat)
    {
        if (lat <= samples[0].Lat)
            return samples[0].Axis;
        if (lat >= samples[^1].Lat)
            return samples[^1].Axis;

        for (var i = 0; i < samples.Count - 1; i++)
        {
            var a = samples[i];
            var b = samples[i + 1];
            if (lat + 0.000001f < a.Lat || lat - 0.000001f > b.Lat)
                continue;

            var span = b.Lat - a.Lat;
            var t = Mathf.Abs(span) < 0.000001f ? 0f : (lat - a.Lat) / span;
            return Mathf.Lerp(a.Axis, b.Axis, t);
        }

        return samples[^1].Axis;
    }

    private static List<Vector2> Graph(Vector2 origin, Vector2 axis, Vector2 lateral, List<Sample> samples)
    {
        var graph = new List<Vector2>(samples.Count);
        for (var i = 0; i < samples.Count; i++)
            graph.Add(FromBite(origin, axis, lateral, samples[i].Axis, samples[i].Lat));
        return graph;
    }

    private static float AxisOf(Vector2 point, Vector2 origin, Vector2 axis) => (point - origin).Dot(axis);

    private static float LatOf(Vector2 point, Vector2 origin, Vector2 lateral) => (point - origin).Dot(lateral);

    private static Vector2 FromBite(Vector2 origin, Vector2 axis, Vector2 lateral, float axisValue, float latValue) =>
        origin + axis * axisValue + lateral * latValue;

    private static Vector2[] Copy(IReadOnlyList<Vector2> polygon)
    {
        var copy = new Vector2[polygon.Count];
        for (var i = 0; i < polygon.Count; i++)
            copy[i] = polygon[i];
        return copy;
    }

    private static Vector2[] Dedupe(List<Vector2> points)
    {
        if (points.Count == 0)
            return [];

        var kept = new List<Vector2> { points[0] };
        for (var i = 1; i < points.Count; i++)
        {
            if (points[i].DistanceSquaredTo(kept[^1]) > 0.45f * 0.45f)
                kept.Add(points[i]);
        }

        if (kept.Count >= 2 && kept[0].DistanceSquaredTo(kept[^1]) <= 0.45f * 0.45f)
            kept.RemoveAt(kept.Count - 1);

        return kept.ToArray();
    }

    private static bool TrySegmentHit(Vector2 a, Vector2 b, Vector2 c, Vector2 d, out float t, out Vector2 point)
    {
        t = 0f;
        point = a;
        var r = b - a;
        var s = d - c;
        var denom = r.X * s.Y - r.Y * s.X;
        if (Mathf.Abs(denom) < 0.00000001f)
            return false;

        var q = c - a;
        t = (q.X * s.Y - q.Y * s.X) / denom;
        var u = (q.X * r.Y - q.Y * r.X) / denom;
        if (t < -0.0001f || t > 1.0001f || u < -0.0001f || u > 1.0001f)
            return false;

        t = Mathf.Clamp(t, 0f, 1f);
        point = a.Lerp(b, t);
        return true;
    }

    private static bool SegmentIntersectsRect(Vector2 a, Vector2 b, Rect2 rect)
    {
        if (rect.HasPoint(a) || rect.HasPoint(b))
            return true;

        var corners = Corners(rect);
        for (var i = 0; i < 4; i++)
        {
            if (TrySegmentHit(a, b, corners[i], corners[(i + 1) % 4], out _, out _))
                return true;
        }

        return false;
    }

    private static Vector2 ClosestOnSegment(Vector2 point, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var lengthSquared = ab.LengthSquared();
        if (lengthSquared < 0.0001f)
            return a;

        var t = Mathf.Clamp((point - a).Dot(ab) / lengthSquared, 0f, 1f);
        return a + ab * t;
    }

    private static Vector2[] Corners(Rect2 rect) =>
    [
        rect.Position,
        new Vector2(rect.End.X, rect.Position.Y),
        rect.End,
        new Vector2(rect.Position.X, rect.End.Y),
    ];

    private static int Mod(int index, int length) => ((index % length) + length) % length;

    private struct Sample(float lat, float axis)
    {
        internal float Lat = lat;

        internal float Axis = axis;
    }
}
