using System.Collections.Generic;
using Godot;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// 盛碗虫（卵／丝）啃咬几何：支持四条框边、按初始面积约 4.5% 的齿状缺口、
/// 56×56 极小残块保底（整块覆盖软狂暴），以及泛化四向斜向呕吐落点规划。
/// </summary>
internal static class DanmakuBowlbugBiteGeometry
{
    /// <summary>单口目标面积占初始标准可玩区面积的比例（约 4.5%）。</summary>
    internal const float TargetAreaFraction = 0.045f;

    /// <summary>残余多边形内必须还能放下的保底方块边长（严格大于 <see cref="DanmakuVineShamblerChompConstants.MinKeptSoulPx"/>）。</summary>
    internal const float MinRemnantSidePx = 56f;

    /// <summary>当剩余面积已接近 56×56 保底块时不再继续缩框，改为整块罩住。</summary>
    private const float RemnantStopAreaPx2 = MinRemnantSidePx * MinRemnantSidePx * 1.45f;

    /// <summary>吐出时相对背离嘴部的斜角（度）。</summary>
    private const float SpitAngleDegrees = 18f;

    /// <summary>吐出起点距嘴边外缘的留白（像素）。</summary>
    private const float SpitStartGapPx = 36f;

    /// <summary>落点须落在沿背离嘴部方向最远这一截里，确保砸在对面绿边上。</summary>
    private const float OppositeBandFraction = 0.28f;

    internal static readonly Vector2[] CardinalAxes =
    [
        Vector2.Right,
        Vector2.Left,
        Vector2.Up,
        Vector2.Down,
    ];

    internal readonly struct BitePlan
    {
        internal Vector2[] Kept { get; init; }

        internal Vector2[] Chunk { get; init; }

        internal Vector2 MouthAxis { get; init; }

        internal Vector2 BiteCentroid { get; init; }

        /// <summary>当前咬点落在原框外缘的中点，用于虫子贴边站位与吐出起手。</summary>
        internal Vector2 MouthAnchor { get; init; }

        /// <summary>已缩至保底残块，不再缩小外框，直接整块罩住。</summary>
        internal bool FullCover { get; init; }
    }

    internal static float PolygonArea(IReadOnlyList<Vector2> polygon)
    {
        if (polygon.Count < 3)
            return 0f;

        double area = 0;
        for (var i = 0; i < polygon.Count; i++)
        {
            var p = polygon[i];
            var q = polygon[(i + 1) % polygon.Count];
            area += p.X * (double)q.Y - q.X * (double)p.Y;
        }

        return Mathf.Abs((float)(area * 0.5));
    }

    /// <summary>
    /// 按优先方向列表尝试规划一口约 4.5% 初始面积的齿状缺口；
    /// 若所有方向均无法在保留 56×56 残块的前提下裁剪，返回整块覆盖的软狂暴计划。
    /// </summary>
    internal static BitePlan PlanBite(
        IReadOnlyList<Vector2> source,
        IReadOnlyList<int> preferredSides,
        float initialArea,
        Vector2 targetPoint,
        Random random)
    {
        var copy = Copy(source);
        if (copy.Length < 3)
            return MakeFullCover(copy, Vector2.Right);

        var currentArea = PolygonArea(copy);
        if (currentArea > RemnantStopAreaPx2)
        {
            for (var i = 0; i < preferredSides.Count; i++)
            {
                var side = ((preferredSides[i] % 4) + 4) % 4;
                var axis = CardinalAxes[side];
                if (TryPlanOnAxis(copy, axis, initialArea, targetPoint, random, out var plan))
                    return plan;
            }
        }

        var coverSide = preferredSides.Count > 0 ? ((preferredSides[0] % 4) + 4) % 4 : 0;
        return MakeFullCover(copy, CardinalAxes[coverSide]);
    }

    internal static bool TryPlanOnAxis(
        IReadOnlyList<Vector2> source,
        Vector2 mouthAxis,
        float initialArea,
        Vector2 targetPoint,
        Random random,
        out BitePlan plan)
    {
        plan = default;
        if (source.Count < 3)
            return false;

        var axis = mouthAxis.LengthSquared() < 0.0001f ? Vector2.Right : mouthAxis.Normalized();
        var lateral = new Vector2(-axis.Y, axis.X);
        var targetArea = Mathf.Max(1400f, initialArea * TargetAreaFraction);

        for (var attempt = 0; attempt < 8; attempt++)
        {
            if (TryPlanAttempt(source, axis, lateral, targetArea, targetPoint, random, attempt, simple: false, out plan))
                return true;
        }

        for (var attempt = 0; attempt < 4; attempt++)
        {
            if (TryPlanAttempt(source, axis, lateral, targetArea, targetPoint, random, attempt, simple: true, out plan))
                return true;
        }

        return false;
    }

    /// <summary>
    /// 泛化四向斜向呕吐：从咬口外侧沿背离 <paramref name="mouthAxis"/> 的方向斜向飞穿战斗框，
    /// 砸在对面最远的一条绿边上。
    /// </summary>
    internal static bool TryPlanSpit(
        Vector2[] polygon,
        Vector2 mouthAxis,
        Vector2 mouthAnchor,
        float slantSign,
        out Vector2 spawn,
        out Vector2 impact,
        out Vector2 inward)
    {
        spawn = Vector2.Zero;
        impact = Vector2.Zero;
        inward = Vector2.Right;
        if (polygon.Length < 3)
            return false;

        var axis = mouthAxis.LengthSquared() < 0.0001f ? Vector2.Right : mouthAxis.Normalized();
        var away = -axis;
        var interior = DanmakuVineShamblerChompGeometry.SafeInteriorPoint(polygon, DanmakuVineShamblerChompGeometry.AreaCentroid(polygon));
        spawn = ResolveMouthSpawn(polygon, interior, axis, mouthAnchor);

        var minAwayProj = float.PositiveInfinity;
        var maxAwayProj = float.NegativeInfinity;
        for (var i = 0; i < polygon.Length; i++)
        {
            var proj = polygon[i].Dot(away);
            minAwayProj = Mathf.Min(minAwayProj, proj);
            maxAwayProj = Mathf.Max(maxAwayProj, proj);
        }

        var span = Mathf.Max(1f, maxAwayProj - minAwayProj);
        var farThreshold = maxAwayProj - span * OppositeBandFraction;

        var desired = Mathf.DegToRad(SpitAngleDegrees) * (slantSign >= 0f ? 1f : -1f);
        for (var attempt = 0; attempt < 9; attempt++)
        {
            var angle = desired * (1f - attempt / 8f);
            var dir = away.Rotated(angle);
            if (!TryHit(polygon, spawn, dir, farthest: true, out var hit, out var edge))
                continue;

            if (hit.Dot(away) < farThreshold)
                continue;

            impact = hit;
            inward = EdgeInward(polygon, edge, away);
            return true;
        }

        // 回退：从内部沿 away 找最远边交点。
        if (TryHit(polygon, interior, away, farthest: true, out var fallbackHit, out var fallbackEdge))
        {
            impact = fallbackHit;
            inward = EdgeInward(polygon, fallbackEdge, away);
            return true;
        }

        var farProbe = interior + away * (span + 24f);
        if (DanmakuVineShamblerChompGeometry.TryProjectToEdge(polygon, farProbe, out impact, out var outward))
        {
            inward = outward.LengthSquared() > 0.0001f ? -outward.Normalized() : axis;
            return true;
        }

        impact = interior;
        inward = axis;
        return true;
    }

    internal static Vector2 FindOuterAnchor(IReadOnlyList<Vector2> polygon, Vector2 mouthAxis, float preferLat)
    {
        if (polygon.Count < 3)
            return Vector2.Zero;

        var axis = mouthAxis.LengthSquared() < 0.0001f ? Vector2.Right : mouthAxis.Normalized();
        var lateral = new Vector2(-axis.Y, axis.X);
        var maxAxis = float.NegativeInfinity;
        var latMin = float.PositiveInfinity;
        var latMax = float.NegativeInfinity;
        for (var i = 0; i < polygon.Count; i++)
        {
            var a = polygon[i].Dot(axis);
            var l = polygon[i].Dot(lateral);
            maxAxis = Mathf.Max(maxAxis, a);
            latMin = Mathf.Min(latMin, l);
            latMax = Mathf.Max(latMax, l);
        }

        var clampedLat = Mathf.Clamp(preferLat, latMin, latMax);
        var bestAxis = float.NegativeInfinity;
        for (var i = 0; i < polygon.Count; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Count];
            var la = a.Dot(lateral);
            var lb = b.Dot(lateral);
            var span = lb - la;
            if (Mathf.Abs(span) < 0.04f)
            {
                if (Mathf.Abs(clampedLat - (la + lb) * 0.5f) <= 2f)
                    bestAxis = Mathf.Max(bestAxis, Mathf.Max(a.Dot(axis), b.Dot(axis)));
                continue;
            }

            var t = (clampedLat - la) / span;
            if (t < -0.001f || t > 1.001f)
                continue;

            bestAxis = Mathf.Max(bestAxis, Mathf.Lerp(a.Dot(axis), b.Dot(axis), Mathf.Clamp(t, 0f, 1f)));
        }

        if (float.IsNegativeInfinity(bestAxis))
            bestAxis = maxAxis;

        return axis * bestAxis + lateral * clampedLat;
    }

    /// <summary>按灵魂到四条外缘的距离升序排列优先啃咬的边索引（避开忙碌边优先）。</summary>
    internal static List<int> OrderSidesToward(
        IReadOnlyList<Vector2> polygon,
        Vector2 soulPoint,
        IReadOnlySet<int>? busySides,
        int? lastSide,
        Random random)
    {
        var bounds = DanmakuVineShamblerChompGeometry.BoundsOf(polygon);
        var distances = new (int Side, float Score)[4];
        for (var side = 0; side < 4; side++)
        {
            var dist = side switch
            {
                0 => Mathf.Abs(bounds.End.X - soulPoint.X),       // Right
                1 => Mathf.Abs(soulPoint.X - bounds.Position.X),  // Left
                2 => Mathf.Abs(soulPoint.Y - bounds.Position.Y),  // Up
                _ => Mathf.Abs(bounds.End.Y - soulPoint.Y),       // Down
            };
            var penalty = 0f;
            if (busySides != null && busySides.Contains(side))
                penalty += 260f;
            if (lastSide == side)
                penalty += 32f;
            var jitter = (float)(random.NextDouble() * 14.0);
            distances[side] = (side, dist + penalty + jitter);
        }

        Array.Sort(distances, (a, b) => a.Score.CompareTo(b.Score));
        var result = new List<int>(4);
        for (var i = 0; i < 4; i++)
            result.Add(distances[i].Side);
        return result;
    }

    private static BitePlan MakeFullCover(Vector2[] polygon, Vector2 axis)
    {
        var centroid = DanmakuVineShamblerChompGeometry.AreaCentroid(polygon);
        var lateral = new Vector2(-axis.Y, axis.X);
        var anchor = FindOuterAnchor(polygon, axis, centroid.Dot(lateral));
        return new BitePlan
        {
            Kept = Copy(polygon),
            Chunk = Copy(polygon),
            MouthAxis = axis,
            BiteCentroid = centroid,
            MouthAnchor = anchor,
            FullCover = true,
        };
    }

    private static bool TryPlanAttempt(
        IReadOnlyList<Vector2> source,
        Vector2 axis,
        Vector2 lateral,
        float targetArea,
        Vector2 targetPoint,
        Random random,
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
            return false;

        var maxAxis = float.NegativeInfinity;
        for (var i = 0; i < silhouette.Count; i++)
            maxAxis = Mathf.Max(maxAxis, silhouette[i].Mouth);

        var band = simple || attempt >= 5 ? 64f : 32f;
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
        if (faceSpan < (simple ? 28f : 42f))
            return false;

        // 目标面积 ~4.5% 初始面积（~5,080 px²），按当前可用脸宽动态选择宽与深。
        var desiredSpan = simple
            ? Mathf.Lerp(118f, 92f, attempt / 3f)
            : Mathf.Lerp(122f, 148f, (float)random.NextDouble()) * (attempt >= 5 ? 0.85f : 1f);
        var maxSpan = faceSpan * (simple ? 0.88f : 0.78f);
        var minSpan = Mathf.Min(42f, maxSpan);
        var notchSpan = Mathf.Clamp(desiredSpan, minSpan, maxSpan);
        var spanFrac = Mathf.Clamp(notchSpan / faceSpan, 0.16f, 0.92f);

        // 中心偏向目标灵魂沿该边的投影，尝试失败时逐步往边缘中段偏移。
        var targetU = Mathf.Clamp((LatOf(targetPoint) - face0) / faceSpan, 0.08f, 0.92f);
        float center;
        if (simple)
        {
            center = attempt switch
            {
                0 => targetU,
                1 => 0.5f,
                2 => 0.34f,
                _ => 0.66f,
            };
        }
        else if (attempt < 4)
        {
            var jitter = (float)((random.NextDouble() * 2.0 - 1.0) * (0.08 + attempt * 0.05));
            center = Mathf.Clamp(targetU + jitter, 0.12f, 0.88f);
        }
        else if (attempt < 6)
        {
            center = attempt == 4 ? 0.35f : 0.65f;
        }
        else
        {
            center = 0.5f;
        }

        var half = spanFrac * 0.5f;
        var u0 = Mathf.Clamp(center - half, 0.02f, 0.98f - spanFrac);
        var u1 = u0 + spanFrac;
        var notch0 = Mathf.Lerp(face0, face1, u0);
        var notch1 = Mathf.Lerp(face0, face1, u1);
        var actualSpan = notch1 - notch0;
        if (actualSpan < 24f)
            return false;

        var midLat = (notch0 + notch1) * 0.5f;
        var midVals = IntersectionsAt(midLat);
        if (midVals.Count < 2)
            return false;

        var thick = MaxOf(midVals) - MinOf(midVals);
        // 积分 ∫_0^1 sin(πu)^0.8 du ≈ 0.684，简化 sin(πu) ≈ 0.637。
        var shapeFactor = simple ? 0.637f : 0.684f;
        var rawDepth = targetArea / Mathf.Max(24f, actualSpan * shapeFactor);
        var depthScale = attempt >= 5 ? 0.78f : 1f;
        var depth = rawDepth * depthScale;
        depth = Mathf.Min(depth, thick * (simple ? 0.34f : 0.42f));
        depth = Mathf.Min(depth, Mathf.Max(0f, thick - (MinRemnantSidePx + 6f)));
        if (simple && attempt >= 2)
            depth = Mathf.Min(depth, thick * 0.25f);

        if (depth < (simple ? 14f : 18f))
            return false;

        var phase = simple ? 0f : (float)(random.NextDouble() * Mathf.Tau);
        var tooth = simple ? 0f : Mathf.Min(9f, depth * 0.21f);

        float CurveAxis(float lat)
        {
            lat = Mathf.Clamp(lat, notch0, notch1);
            var span = notch1 - notch0;
            var u = span < 0.001f ? 0f : (lat - notch0) / span;
            var sine = Mathf.Sin(Mathf.Pi * Mathf.Clamp(u, 0f, 1f));
            float window;
            if (sine <= 0.0001f || float.IsNaN(sine))
                window = 0f;
            else
                window = simple ? sine : Mathf.Pow(sine, 0.8f);
            if (float.IsNaN(window) || window < 0f)
                window = 0f;
            var teeth = Mathf.Sin(u * Mathf.Pi * 9f + phase) * tooth * window;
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

        const int sampleCount = 25;
        var samples = new List<Vector2>(sampleCount);
        for (var i = 0; i < sampleCount; i++)
        {
            var lat = Mathf.Lerp(notch0, notch1, i / (sampleCount - 1f));
            var axisValue = CurveAxis(lat);
            if (float.IsNaN(axisValue) || float.IsInfinity(axisValue))
            {
                var fallback = IntersectionsAt(lat);
                if (fallback.Count == 0)
                    return false;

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
            return false;

        var poly = new List<Vector2>(source.Count);
        for (var i = 0; i < source.Count; i++)
            poly.Add(source[(start + i) % source.Count]);

        static void AddPoint(List<Vector2> output, Vector2 point)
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
            return false;

        var chunkPts = new List<Vector2>(runs[0]);
        AppendCurve(chunkPts, runs[0][^1], runs[0][0]);
        var keptPoly = Dedupe(keptPts);
        var chunkPoly = Dedupe(chunkPts);
        if (keptPoly.Length < 4 || chunkPoly.Length < 4)
            return false;

        var mouth = MaxOf(midVals);
        var back = MinOf(midVals);
        var cutAtMid = CurveAxis(midLat);
        if (float.IsNaN(cutAtMid))
            return false;

        var probe = From((mouth + cutAtMid) * 0.5f, midLat);
        if (!DanmakuVineShamblerChompGeometry.ContainsPoint(source, probe)
            || DanmakuVineShamblerChompGeometry.ContainsPoint(keptPoly, probe)
            || !DanmakuVineShamblerChompGeometry.ContainsPoint(chunkPoly, probe))
            return false;

        for (var i = 0; i < chunkPoly.Length; i++)
        {
            var point = chunkPoly[i];
            if (DanmakuVineShamblerChompGeometry.ContainsPoint(source, point))
                continue;
            if (DistanceToPolygon(source, point) > 1.8f)
                return false;
        }

        var chunkArea = PolygonArea(chunkPoly);
        var polyArea = PolygonArea(source);
        var minChunk = simple ? 320f : 650f;
        var maxChunk = Mathf.Max(targetArea * 1.9f, polyArea * 0.35f);
        if (polyArea < 1f || chunkArea < minChunk || chunkArea > maxChunk)
            return false;

        var interior = From(back + Mathf.Min(26f, (mouth - back) * 0.25f), midLat);
        if (!DanmakuVineShamblerChompGeometry.ContainsPoint(keptPoly, interior))
            return false;

        var shared = 0;
        for (var i = 1; i < samples.Count - 1; i++)
        {
            if (Near(keptPoly, samples[i]) && Near(chunkPoly, samples[i]))
                shared++;
        }

        if (shared < (simple ? 4 : samples.Count - 5))
            return false;

        if (!FitsSquare(keptPoly, MinRemnantSidePx))
            return false;

        var biteCentroid = DanmakuVineShamblerChompGeometry.AreaCentroid(chunkPoly);
        if (!DanmakuVineShamblerChompGeometry.ContainsPoint(chunkPoly, biteCentroid)
            || !DanmakuVineShamblerChompGeometry.ContainsPoint(source, biteCentroid))
            biteCentroid = probe;

        plan = new BitePlan
        {
            Kept = keptPoly,
            Chunk = chunkPoly,
            MouthAxis = axis,
            BiteCentroid = biteCentroid,
            MouthAnchor = From(mouth, midLat),
            FullCover = false,
        };
        return true;
    }

    internal static bool FitsSquare(IReadOnlyList<Vector2> polygon, float side)
    {
        if (polygon.Count < 3 || side <= 1f)
            return false;

        var bounds = DanmakuVineShamblerChompGeometry.BoundsOf(polygon);
        if (bounds.Size.X + 0.5f < side || bounds.Size.Y + 0.5f < side)
            return false;

        var centered = new Rect2(bounds.GetCenter() - new Vector2(side, side) * 0.5f, new Vector2(side, side));
        if (SquareInside(polygon, centered))
            return true;

        const float step = 10f;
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
        if (!DanmakuVineShamblerChompGeometry.ContainsPoint(polygon, square.GetCenter()))
            return false;

        Vector2[] corners =
        [
            square.Position,
            new Vector2(square.End.X, square.Position.Y),
            square.End,
            new Vector2(square.Position.X, square.End.Y),
        ];
        for (var i = 0; i < 4; i++)
        {
            if (!DanmakuVineShamblerChompGeometry.ContainsPoint(polygon, corners[i]))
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

    private static Vector2 ResolveMouthSpawn(Vector2[] polygon, Vector2 interior, Vector2 axis, Vector2 mouthAnchor)
    {
        var start = mouthAnchor + axis * SpitStartGapPx;
        if (!DanmakuVineShamblerChompGeometry.ContainsPoint(polygon, start))
            return start;

        var point = interior;
        for (var i = 0; i < 48; i++)
        {
            point += axis * 10f;
            if (!DanmakuVineShamblerChompGeometry.ContainsPoint(polygon, point))
                break;
        }

        return point + axis * SpitStartGapPx;
    }

    private static bool TryHit(
        Vector2[] polygon,
        Vector2 origin,
        Vector2 direction,
        bool farthest,
        out Vector2 point,
        out int edge)
    {
        point = origin;
        edge = -1;
        var best = farthest ? -1f : float.MaxValue;
        var found = false;
        var dir = direction.LengthSquared() < 0.0001f ? Vector2.Left : direction.Normalized();
        var n = polygon.Length;
        for (var i = 0; i < n; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % n];
            if (!TryRayHitEdge(origin, dir, a, b, out var distance, out var hit))
                continue;
            if (distance <= 0.75f)
                continue;

            var better = farthest ? distance > best : distance < best;
            if (!better)
                continue;

            best = distance;
            point = hit;
            edge = i;
            found = true;
        }

        return found;
    }

    private static bool TryRayHitEdge(
        Vector2 origin,
        Vector2 direction,
        Vector2 a,
        Vector2 b,
        out float distance,
        out Vector2 point)
    {
        distance = 0f;
        point = origin;
        var edge = b - a;
        var denom = direction.X * edge.Y - direction.Y * edge.X;
        if (Mathf.Abs(denom) < 0.0000001f)
            return false;

        var q = a - origin;
        var t = (q.X * edge.Y - q.Y * edge.X) / denom;
        var u = (q.X * direction.Y - q.Y * direction.X) / denom;
        if (t <= 0f || u < -0.0001f || u > 1.0001f)
            return false;

        distance = t;
        point = origin + direction * t;
        return true;
    }

    private static Vector2 EdgeInward(Vector2[] polygon, int edgeIndex, Vector2 fallbackAway)
    {
        var fallback = -fallbackAway;
        if (edgeIndex < 0 || polygon.Length < 3)
            return fallback;

        var a = polygon[edgeIndex];
        var b = polygon[(edgeIndex + 1) % polygon.Length];
        var tangent = b - a;
        if (tangent.LengthSquared() < 0.0001f)
            return fallback;

        tangent = tangent.Normalized();
        var normal = new Vector2(-tangent.Y, tangent.X);
        var mid = (a + b) * 0.5f;
        if (!DanmakuVineShamblerChompGeometry.ContainsPoint(polygon, mid + normal * 2f))
            normal = -normal;
        return normal.LengthSquared() < 0.0001f ? fallback : normal.Normalized();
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

    private static Vector2 ClosestOnSegment(Vector2 point, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var lenSq = ab.LengthSquared();
        if (lenSq < 0.0001f)
            return a;

        var t = Mathf.Clamp((point - a).Dot(ab) / lenSq, 0f, 1f);
        return a + ab * t;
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

    private static bool SegmentIntersectsRect(Vector2 a, Vector2 b, Rect2 rect)
    {
        if (rect.HasPoint(a) || rect.HasPoint(b))
            return true;

        Vector2[] corners =
        [
            rect.Position,
            new Vector2(rect.End.X, rect.Position.Y),
            rect.End,
            new Vector2(rect.Position.X, rect.End.Y),
        ];
        for (var i = 0; i < 4; i++)
        {
            if (TrySegmentHit(a, b, corners[i], corners[(i + 1) % 4]))
                return true;
        }

        return false;
    }

    private static bool TrySegmentHit(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        var r = b - a;
        var s = d - c;
        var denom = r.X * s.Y - r.Y * s.X;
        if (Mathf.Abs(denom) < 0.00000001f)
            return false;

        var q = c - a;
        var t = (q.X * s.Y - q.Y * s.X) / denom;
        var u = (q.X * r.Y - q.Y * r.X) / denom;
        return t >= -0.0001f && t <= 1.0001f && u >= -0.0001f && u <= 1.0001f;
    }

    private static Vector2[] Copy(IReadOnlyList<Vector2> polygon)
    {
        var copy = new Vector2[polygon.Count];
        for (var i = 0; i < polygon.Count; i++)
            copy[i] = polygon[i];
        return copy;
    }
}
