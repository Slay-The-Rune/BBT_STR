using System.Collections.Generic;
using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// 大啃的多边形：从朝嘴的那一侧咬下一块相连的缺口。预警和真正去掉的区域是同一条切口。
/// </summary>
internal static class DanmakuVineShamblerChompGeometry
{
    internal readonly struct BitePlan
    {
        internal Vector2[] Kept { get; init; }

        internal Vector2[] Chunk { get; init; }

        /// <summary>缺口面积重心。挥击的转向按它相对框重心的位置来。</summary>
        internal Vector2 BiteCentroid { get; init; }
    }

    /// <summary>
    /// 从 <paramref name="mouthAxis"/> 那一侧咬下一块缺口。切口只跟当前多边形相交，
    /// 预警用的 <see cref="BitePlan.Chunk"/> 和留下的边是同一条曲线。
    /// </summary>
    internal static bool TryPlanBite(IReadOnlyList<Vector2> polygon, Vector2 mouthAxis, int biteIndex, out BitePlan plan)
    {
        plan = default;
        if (polygon.Count < 3)
        {
            GD.PrintErr("[Chomp] notch planner failed: polygon");
            return false;
        }

        var axis = mouthAxis.LengthSquared() < 0.0001f ? Vector2.Right : mouthAxis.Normalized();
        var lateral = new Vector2(-axis.Y, axis.X);
        for (var attempt = 0; attempt < 8; attempt++)
        {
            if (TryPlanBiteAttempt(polygon, axis, lateral, biteIndex, attempt, simple: false, out plan))
                return true;
        }

        GD.PrintErr($"[Chomp] notch planner failed: {_rejectReason}");
        return false;
    }

    /// <summary>
    /// 精细切口失败时用的直缺口。没有分数次幂，端点不会变成 NaN。
    /// </summary>
    internal static bool TryPlanSimpleBite(IReadOnlyList<Vector2> polygon, Vector2 mouthAxis, int biteIndex, out BitePlan plan)
    {
        plan = default;
        if (polygon.Count < 3)
        {
            GD.PrintErr("[Chomp] simple notch failed: polygon");
            return false;
        }

        var axis = mouthAxis.LengthSquared() < 0.0001f ? Vector2.Right : mouthAxis.Normalized();
        var lateral = new Vector2(-axis.Y, axis.X);
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (TryPlanBiteAttempt(polygon, axis, lateral, biteIndex, attempt, simple: true, out plan))
                return true;
        }

        GD.PrintErr($"[Chomp] simple notch failed: {_rejectReason}");
        return false;
    }

    internal static Vector2 AreaCentroid(IReadOnlyList<Vector2> polygon)
    {
        if (polygon.Count == 0)
            return Vector2.Zero;

        double area = 0;
        double cx = 0;
        double cy = 0;
        for (var i = 0; i < polygon.Count; i++)
        {
            var p = polygon[i];
            var q = polygon[(i + 1) % polygon.Count];
            var cross = p.X * (double)q.Y - q.X * (double)p.Y;
            area += cross;
            cx += (p.X + q.X) * cross;
            cy += (p.Y + q.Y) * cross;
        }

        if (Mathf.Abs((float)area) < 0.001f)
            return Centroid(polygon);

        return new Vector2((float)(cx / (3 * area)), (float)(cy / (3 * area)));
    }

    private static string _rejectReason = "";

    private static bool Fail(string why)
    {
        _rejectReason = why;
        return false;
    }

    private static bool TryPlanBiteAttempt(
        IReadOnlyList<Vector2> source,
        Vector2 axis,
        Vector2 lateral,
        int biteIndex,
        int attempt,
        bool simple,
        out BitePlan plan)
    {
        plan = default;
        float AxisOf(Vector2 point) => point.Dot(axis);
        float LatOf(Vector2 point) => point.Dot(lateral);
        Vector2 From(float axisValue, float latValue) => axis * axisValue + lateral * latValue;

        List<float> IntersectionsAt(float latQuery)
        {
            var values = new List<float>(4);
            var count = source.Count;
            for (var i = 0; i < count; i++)
            {
                var a = source[i];
                var b = source[(i + 1) % count];
                var latA = LatOf(a);
                var latB = LatOf(b);
                var span = latB - latA;
                if (Mathf.Abs(span) < 0.04f)
                {
                    if (Mathf.Abs(latQuery - (latA + latB) * 0.5f) <= 0.06f)
                    {
                        values.Add(AxisOf(a));
                        values.Add(AxisOf(b));
                    }

                    continue;
                }

                var t = (latQuery - latA) / span;
                if (t < -0.0001f || t > 1.0001f)
                    continue;

                values.Add(Mathf.Lerp(AxisOf(a), AxisOf(b), Mathf.Clamp(t, 0f, 1f)));
            }

            return values;
        }

        static float MaxOf(List<float> values)
        {
            var best = float.NegativeInfinity;
            for (var i = 0; i < values.Count; i++)
                best = Mathf.Max(best, values[i]);
            return best;
        }

        static float MinOf(List<float> values)
        {
            var best = float.PositiveInfinity;
            for (var i = 0; i < values.Count; i++)
                best = Mathf.Min(best, values[i]);
            return best;
        }

        var latMin = float.PositiveInfinity;
        var latMax = float.NegativeInfinity;
        for (var i = 0; i < source.Count; i++)
        {
            var lat = LatOf(source[i]);
            latMin = Mathf.Min(latMin, lat);
            latMax = Mathf.Max(latMax, lat);
        }

        var silhouette = new List<(float Lat, float Mouth, float Back)>(72);
        for (var i = 0; i < 72; i++)
        {
            var lat = Mathf.Lerp(latMin, latMax, i / 71f);
            var vals = IntersectionsAt(lat);
            if (vals.Count == 0)
                continue;

            silhouette.Add((lat, MaxOf(vals), MinOf(vals)));
        }

        if (silhouette.Count < 4)
            return Fail("silhouette");

        var maxAxis = float.NegativeInfinity;
        for (var i = 0; i < silhouette.Count; i++)
            maxAxis = Mathf.Max(maxAxis, silhouette[i].Mouth);

        var band = simple || attempt >= 5 ? 70f : 36f;
        var facing = new List<(float Lat, float Mouth, float Back)>();
        for (var i = 0; i < silhouette.Count; i++)
        {
            if (silhouette[i].Mouth >= maxAxis - band)
                facing.Add(silhouette[i]);
        }

        if (facing.Count < 3)
            facing = silhouette;

        var face0 = facing[0].Lat;
        var face1 = facing[^1].Lat;
        var faceSpan = face1 - face0;
        if (faceSpan < (simple ? 32f : 48f))
            return Fail("facespan");

        float spanFrac;
        float center;
        if (simple)
        {
            spanFrac = attempt == 0 ? 0.46f : 0.36f;
            center = attempt switch
            {
                0 => 0.5f,
                1 => 0.38f,
                _ => 0.62f,
            };
        }
        else
        {
            spanFrac = attempt >= 6
                ? 0.40f
                : Mathf.Lerp(
                    DanmakuVineShamblerChompConstants.BiteSpanMin,
                    DanmakuVineShamblerChompConstants.BiteSpanMax,
                    GD.Randf());
            center = 0.5f + (biteIndex % 2 == 0 ? -0.06f : 0.06f) + (float)GD.RandRange(-0.14, 0.14);
            if (attempt >= 6)
                center = 0.5f;
        }

        var half = spanFrac * 0.5f;
        var u0 = Mathf.Clamp(center - half, 0.03f, 0.97f - spanFrac);
        var u1 = u0 + spanFrac;
        var notch0 = Mathf.Lerp(face0, face1, u0);
        var notch1 = Mathf.Lerp(face0, face1, u1);
        var midLat = (notch0 + notch1) * 0.5f;
        var midVals = IntersectionsAt(midLat);
        if (midVals.Count < 2)
            return Fail("thickness");

        var thick = MaxOf(midVals) - MinOf(midVals);
        float depth;
        if (simple)
        {
            depth = Mathf.Min(70f, thick * 0.275f);
            depth = Mathf.Min(depth, Mathf.Max(0f, thick - 80f));
            if (attempt > 0)
                depth = Mathf.Min(depth, thick * 0.2f);
        }
        else
        {
            depth = (float)GD.RandRange(
                DanmakuVineShamblerChompConstants.BiteDepthMinPx,
                DanmakuVineShamblerChompConstants.BiteDepthMaxPx);
            depth = Mathf.Min(depth, thick * DanmakuVineShamblerChompConstants.BiteDepthFraction);
            depth = Mathf.Min(depth, Mathf.Max(0f, thick - DanmakuVineShamblerChompConstants.BiteKeepMinPx));
            if (attempt >= 5)
                depth = Mathf.Min(depth > 0f ? depth : 40f, thick * 0.2f);
        }

        if (depth < 20f)
        {
            if (!simple)
                return Fail("depth");

            depth = Mathf.Min(35f, thick * 0.19f);
            if (depth < 12f)
                return Fail("depth");
        }

        var phase = simple ? 0f : (float)GD.RandRange(0, Mathf.Tau);
        var tooth = simple ? 0f : DanmakuVineShamblerChompConstants.BiteToothPx;

        float CurveAxis(float lat)
        {
            lat = Mathf.Clamp(lat, notch0, notch1);
            var span = notch1 - notch0;
            var u = span < 0.001f ? 0f : (lat - notch0) / span;
            // float32 的 sin(π) 是很小的负数。直接做 x^0.8 会得到 NaN，整口切口被拒，啃咬直接结束。
            var sine = Mathf.Sin(Mathf.Pi * Mathf.Clamp(u, 0f, 1f));
            float window;
            if (sine <= 0.0001f || float.IsNaN(sine))
                window = 0f;
            else
                window = simple ? sine : Mathf.Pow(sine, 0.8f);
            if (float.IsNaN(window) || window < 0f)
                window = 0f;
            var teeth = Mathf.Sin(u * Mathf.Pi * 3f + phase) * tooth * window;
            var cut = Mathf.Clamp(depth * window + teeth, 0f, depth + tooth);
            if (float.IsNaN(cut))
                cut = 0f;
            var vals = IntersectionsAt(lat);
            if (vals.Count == 0)
                return float.NaN;

            return MaxOf(vals) - cut;
        }

        float Signed(Vector2 point)
        {
            var lat = LatOf(point);
            if (lat < notch0 - 0.01f || lat > notch1 + 0.01f)
                return -1f;

            var limit = CurveAxis(lat);
            if (float.IsNaN(limit))
                return -1f;

            return AxisOf(point) - limit;
        }

        var samples = new List<Vector2>(18);
        for (var i = 0; i < 18; i++)
        {
            var lat = Mathf.Lerp(notch0, notch1, i / 17f);
            var axisValue = CurveAxis(lat);
            if (float.IsNaN(axisValue) || float.IsInfinity(axisValue))
            {
                var fallback = IntersectionsAt(lat);
                if (fallback.Count == 0)
                    return Fail("curve");

                axisValue = MaxOf(fallback);
            }

            samples.Add(From(axisValue, lat));
        }

        var start = -1;
        for (var i = 0; i < source.Count; i++)
        {
            if (Signed(source[i]) <= 0f)
            {
                start = i;
                break;
            }
        }

        if (start < 0)
            return Fail("inside");

        var poly = new List<Vector2>(source.Count);
        for (var i = 0; i < source.Count; i++)
            poly.Add(source[(start + i) % source.Count]);

        void AddPoint(List<Vector2> output, Vector2 point)
        {
            if (output.Count == 0 || output[^1].DistanceSquaredTo(point) > 0.35f * 0.35f)
                output.Add(point);
        }

        void AppendCurve(List<Vector2> output, Vector2 from, Vector2 to)
        {
            var fromLat = LatOf(from);
            var toLat = LatOf(to);
            var lo = Mathf.Min(fromLat, toLat);
            var hi = Mathf.Max(fromLat, toLat);
            if (toLat >= fromLat)
            {
                for (var i = 0; i < samples.Count; i++)
                    Consider(samples[i]);
            }
            else
            {
                for (var i = samples.Count - 1; i >= 0; i--)
                    Consider(samples[i]);
            }

            void Consider(Vector2 sample)
            {
                var sampleLat = LatOf(sample);
                if (sampleLat > lo + 0.4f && sampleLat < hi - 0.4f)
                    AddPoint(output, sample);
            }
        }

        List<(float T, Vector2 Point)> EdgeCrossings(Vector2 a, Vector2 b)
        {
            var hits = new List<(float T, Vector2 Point)>();
            var steps = Math.Max(8, Mathf.CeilToInt(a.DistanceTo(b) / 8f));
            var prev = Signed(a);
            var prevT = 0f;
            for (var i = 1; i <= steps; i++)
            {
                var t = i / (float)steps;
                var now = Signed(a.Lerp(b, t));
                if ((prev > 0f) == (now > 0f))
                {
                    prev = now;
                    prevT = t;
                    continue;
                }

                var lo = prevT;
                var hi = t;
                var prevPositive = prev > 0f;
                for (var step = 0; step < 20; step++)
                {
                    var midT = (lo + hi) * 0.5f;
                    if ((Signed(a.Lerp(b, midT)) > 0f) == prevPositive)
                        lo = midT;
                    else
                        hi = midT;
                }

                var ht = (lo + hi) * 0.5f;
                var ly = Mathf.Clamp(LatOf(a.Lerp(b, ht)), notch0, notch1);
                var axisValue = CurveAxis(ly);
                prev = now;
                prevT = ht;
                if (float.IsNaN(axisValue))
                    continue;

                var snapped = From(axisValue, ly);
                if (hits.Count > 0 && hits[^1].Point.DistanceSquaredTo(snapped) <= 2.25f)
                    continue;

                hits.Add((ht, snapped));
            }

            return hits;
        }

        var keptPts = new List<Vector2>();
        var runs = new List<List<Vector2>>();
        List<Vector2>? current = null;
        var entry = Vector2.Zero;
        var hasEntry = false;
        var hitCount = 0;
        for (var i = 0; i < poly.Count; i++)
        {
            var a = poly[i];
            var b = poly[(i + 1) % poly.Count];
            if (Signed(a) <= 0f)
                AddPoint(keptPts, a);
            else if (current == null)
                current = [a];
            else
                current.Add(a);

            var cursorIn = Signed(a) > 0f;
            foreach (var (_, point) in EdgeCrossings(a, b))
            {
                hitCount++;
                if (cursorIn)
                {
                    current ??= [];
                    AddPoint(current, point);
                    if (hasEntry)
                        AppendCurve(keptPts, entry, point);
                    AddPoint(keptPts, point);
                    runs.Add(current);
                    current = null;
                    hasEntry = false;
                    cursorIn = false;
                }
                else
                {
                    AddPoint(keptPts, point);
                    entry = point;
                    hasEntry = true;
                    current = [point];
                    cursorIn = true;
                }
            }
        }

        if (current != null)
            runs.Add(current);
        if (hitCount != 2 || runs.Count != 1 || runs[0].Count < 2)
            return Fail($"hits {hitCount} runs {runs.Count}");

        var chunkPts = new List<Vector2>(runs[0]);
        AppendCurve(chunkPts, runs[0][^1], runs[0][0]);
        var keptPoly = Dedupe(keptPts);
        var chunkPoly = Dedupe(chunkPts);
        if (keptPoly.Length < 4 || chunkPoly.Length < 4)
            return Fail("short");

        var mouth = MaxOf(midVals);
        var back = MinOf(midVals);
        var cutAtMid = CurveAxis(midLat);
        if (float.IsNaN(cutAtMid))
            return Fail("mid");

        var probe = From((mouth + cutAtMid) * 0.5f, midLat);
        if (!ContainsPoint(source, probe) || ContainsPoint(keptPoly, probe) || !ContainsPoint(chunkPoly, probe))
            return Fail("probe");

        for (var i = 0; i < chunkPoly.Length; i++)
        {
            var point = chunkPoly[i];
            if (ContainsPoint(source, point))
                continue;
            if (DistanceToPolygon(source, point) > 1.6f)
                return Fail("outside");
        }

        var chunkArea = Mathf.Abs(SignedArea(chunkPoly));
        var polyArea = Mathf.Abs(SignedArea(source));
        var minChunk = simple ? 180f : 500f;
        if (polyArea < 1f
            || chunkArea < minChunk
            || chunkArea > polyArea * DanmakuVineShamblerChompConstants.BiteMaxAreaFraction)
            return Fail("area");

        var interior = From(back + Mathf.Min(30f, (mouth - back) * 0.25f), midLat);
        if (!ContainsPoint(keptPoly, interior))
            return Fail("interior");

        var shared = 0;
        for (var i = 1; i < samples.Count - 1; i++)
        {
            if (Near(keptPoly, samples[i]) && Near(chunkPoly, samples[i]))
                shared++;
        }

        if (shared < (simple ? 4 : samples.Count - 4))
            return Fail($"shared {shared}");

        var biteCentroid = AreaCentroid(chunkPoly);
        if (!ContainsPoint(chunkPoly, biteCentroid) || !ContainsPoint(source, biteCentroid))
        {
            if (!simple)
                return Fail("centroid");

            biteCentroid = probe;
        }

        if (!FitsSoul(keptPoly))
            return Fail("soul");

        plan = new BitePlan
        {
            Kept = keptPoly,
            Chunk = chunkPoly,
            BiteCentroid = biteCentroid,
        };
        return true;
    }

    /// <summary>留下的多边形里要放得下心的判定，再算上向内收的一圈。</summary>
    private static bool FitsSoul(IReadOnlyList<Vector2> polygon)
    {
        var side = DanmakuVineShamblerChompConstants.MinKeptSoulPx;
        if (polygon.Count < 3 || side <= 1f)
            return false;

        var bounds = BoundsOf(polygon);
        if (bounds.Size.X + 0.5f < side || bounds.Size.Y + 0.5f < side)
            return false;

        var centered = new Rect2(bounds.GetCenter() - new Vector2(side, side) * 0.5f, new Vector2(side, side));
        if (SquareInside(polygon, centered))
            return true;

        const float step = 12f;
        var x1 = bounds.End.X - side;
        var y1 = bounds.End.Y - side;
        for (var y = bounds.Position.Y; y <= y1 + 0.01f; y += step)
        {
            for (var x = bounds.Position.X; x <= x1 + 0.01f; x += step)
            {
                if (SquareInside(polygon, new Rect2(x, y, side, side)))
                    return true;
            }
        }

        return SquareInside(polygon, new Rect2(x1, y1, side, side));
    }

    private static bool SquareInside(IReadOnlyList<Vector2> polygon, Rect2 square)
    {
        if (square.Size.X <= 1f || square.Size.Y <= 1f)
            return false;
        if (!ContainsPoint(polygon, square.GetCenter()))
            return false;

        var corners = Corners(square);
        for (var i = 0; i < corners.Length; i++)
        {
            if (!ContainsPoint(polygon, corners[i]))
                return false;
        }

        var inner = new Rect2(square.Position + new Vector2(0.75f, 0.75f), square.Size - new Vector2(1.5f, 1.5f));
        for (var i = 0; i < polygon.Count; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Count];
            if (SegmentIntersectsRect(a, b, inner))
                return false;
        }

        return true;
    }

    private static float SignedArea(IReadOnlyList<Vector2> polygon)
    {
        double area = 0;
        for (var i = 0; i < polygon.Count; i++)
        {
            var p = polygon[i];
            var q = polygon[(i + 1) % polygon.Count];
            area += p.X * (double)q.Y - q.X * (double)p.Y;
        }

        return (float)(area * 0.5);
    }

    private static float DistanceToPolygon(IReadOnlyList<Vector2> polygon, Vector2 point)
    {
        var best = float.MaxValue;
        for (var i = 0; i < polygon.Count; i++)
        {
            var distance = point.DistanceTo(ClosestOnSegment(point, polygon[i], polygon[(i + 1) % polygon.Count]));
            best = Mathf.Min(best, distance);
        }

        return best;
    }

    private static bool Near(IReadOnlyList<Vector2> polygon, Vector2 point)
    {
        for (var i = 0; i < polygon.Count; i++)
        {
            if (polygon[i].DistanceSquaredTo(point) < 6.25f)
                return true;
        }

        return false;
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

    /// <summary>边上离 <paramref name="point"/> 最近的点，以及朝外的法线。藤根被咬掉之后靠这个贴回去。</summary>
    internal static bool TryProjectToEdge(IReadOnlyList<Vector2> polygon, Vector2 point, out Vector2 closest, out Vector2 outward)
    {
        if (!TryClosestBoundary(polygon, point, out closest, out var inward))
        {
            outward = Vector2.Zero;
            return false;
        }

        outward = inward.LengthSquared() > 0.0001f ? -inward : Vector2.Zero;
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

}
