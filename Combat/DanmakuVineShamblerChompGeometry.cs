using System.Collections.Generic;
using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// 大啃的多边形：嘴这一侧连框心一起啃掉，安全区是一块每口都会挪走的口袋。
/// 口袋尽量大，但站着不动的人、以及贴着嘴的那一缘，都不在里面。
/// </summary>
internal static class DanmakuVineShamblerChompGeometry
{
    internal readonly struct BitePlan
    {
        internal Vector2[] Kept { get; init; }

        internal Vector2[] Chunk { get; init; }

        /// <summary>这一口之后还站得住的轴对齐范围。下一转用它，不跟锯齿走。</summary>
        internal Rect2 Safe { get; init; }
    }

    /// <summary>
    /// 把嘴这一侧连框心一起啃掉，只在远处留一个心形放得下的口袋。
    /// 口袋每口换地方：上一口躲开的人被转框夹到的位置，不在下一只口袋里。
    /// </summary>
    internal static bool TryPlanBite(
        Rect2 safe,
        Rect2 previousSafe,
        float turnRadians,
        Vector2 corePoint,
        int biteIndex,
        out BitePlan plan)
    {
        plan = default;
        var outer = new Box(safe.Position.X, safe.Position.Y, safe.End.X, safe.End.Y);
        if (outer.X1 - outer.X0 < 8f || outer.Y1 - outer.Y0 < 8f)
            return false;

        var noise = new EdgeNoise(GD.Randf() * Mathf.Tau, (float)GD.RandRange(5.0, 13.0));
        var forbidden = biteIndex <= 0
            ? new List<Vector2> { corePoint, corePoint + new Vector2(48f, 0f), corePoint + new Vector2(0f, 36f), corePoint + new Vector2(0f, -36f) }
            : LandedSurvivors(previousSafe, safe, corePoint, turnRadians);
        if (!TryPickPocket(outer, forbidden, corePoint, biteIndex, out var pocket))
            pocket = FallbackPocket(outer, forbidden, corePoint);
        if (pocket.X1 - pocket.X0 < 36f || pocket.Y1 - pocket.Y0 < 36f)
            return false;

        var kept = PocketPolygon(outer, pocket, noise);
        var chunk = ChunkPolygon(outer, pocket, noise);
        if (kept.Length < 3 || chunk.Length < 3)
            return false;
        if (!ContainsPoint(kept, new Vector2((pocket.X0 + pocket.X1) * 0.5f, (pocket.Y0 + pocket.Y1) * 0.5f)))
            return false;

        plan = new BitePlan
        {
            Kept = kept,
            Chunk = chunk,
            Safe = new Rect2(pocket.X0, pocket.Y0, pocket.X1 - pocket.X0, pocket.Y1 - pocket.Y0),
        };
        return true;
    }

    private readonly struct Box(float x0, float y0, float x1, float y1)
    {
        internal float X0 { get; } = x0;

        internal float Y0 { get; } = y0;

        internal float X1 { get; } = x1;

        internal float Y1 { get; } = y1;

        internal bool Contains(Vector2 point, float pad = 0f) =>
            X0 + pad <= point.X && point.X <= X1 - pad && Y0 + pad <= point.Y && point.Y <= Y1 - pad;

        internal float Gap(Vector2 point)
        {
            if (Contains(point))
                return -1f;

            var x = Mathf.Clamp(point.X, X0, X1);
            var y = Mathf.Clamp(point.Y, Y0, Y1);
            return point.DistanceTo(new Vector2(x, y));
        }
    }

    /// <summary>上一只口袋里的人没有跟着转，被转后的范围夹住后落在这些点上。</summary>
    private static List<Vector2> LandedSurvivors(Rect2 previous, Rect2 current, Vector2 corePoint, float ccwRadians)
    {
        var landed = new List<Vector2>(25);
        var x0 = previous.Position.X;
        var y0 = previous.Position.Y;
        var x1 = previous.End.X;
        var y1 = previous.End.Y;
        for (var i = 0; i < 5; i++)
        {
            for (var j = 0; j < 5; j++)
            {
                var sample = new Vector2(
                    Mathf.Lerp(x0, x1, i / 4f),
                    Mathf.Lerp(y0, y1, j / 4f));
                var stayed = StickInRotatedRect(sample, previous, corePoint, ccwRadians);
                landed.Add(new Vector2(
                    Mathf.Clamp(stayed.X, current.Position.X, current.End.X),
                    Mathf.Clamp(stayed.Y, current.Position.Y, current.End.Y)));
            }
        }

        return landed;
    }

    /// <summary>人停在原地。还在转后的矩形里就不动，否则贴到最近的边上。</summary>
    private static Vector2 StickInRotatedRect(Vector2 start, Rect2 oldRect, Vector2 corePoint, float ccwRadians)
    {
        var local = RotateAround([start], corePoint, -ccwRadians)[0];
        var inside = oldRect.Position.X <= local.X && local.X <= oldRect.End.X
            && oldRect.Position.Y <= local.Y && local.Y <= oldRect.End.Y;
        if (inside)
            return start;

        var clamped = new Vector2(
            Mathf.Clamp(local.X, oldRect.Position.X, oldRect.End.X),
            Mathf.Clamp(local.Y, oldRect.Position.Y, oldRect.End.Y));
        return RotateAround([clamped], corePoint, ccwRadians)[0];
    }

    private static Vector2 ClampHeart(Rect2 rect, Vector2 point)
    {
        const float heart = 40f;
        var margin = heart * 0.5f + 4f;
        var x0 = rect.Position.X;
        var y0 = rect.Position.Y;
        var x1 = rect.End.X;
        var y1 = rect.End.Y;
        if (x1 - x0 <= heart + 8f || y1 - y0 <= heart + 8f)
            return rect.GetCenter();

        return new Vector2(
            Mathf.Clamp(point.X, x0 + margin, x1 - margin),
            Mathf.Clamp(point.Y, y0 + margin, y1 - margin));
    }

    private static bool TryPickPocket(Box outer, List<Vector2> forbidden, Vector2 corePoint, int biteIndex, out Box pocket)
    {
        pocket = default;
        var width = outer.X1 - outer.X0;
        var height = outer.Y1 - outer.Y0;
        if (biteIndex <= 0 && width > 200f && height > 200f)
        {
            var threat = Mathf.Clamp((float)GD.RandRange(48.0, 88.0), 40f, corePoint.X - outer.X0 - DanmakuVineShamblerChompConstants.PocketMinPx);
            var lane = outer.X0 + Mathf.Min(width - 36f, corePoint.X - outer.X0 - threat);
            lane = Mathf.Max(lane, outer.X0 + DanmakuVineShamblerChompConstants.PocketMinPx);
            var maxTrim = Mathf.Max(0f, height - 140f);
            var trimTop = (float)GD.RandRange(0.0, maxTrim * 0.55);
            var trimBottom = (float)GD.RandRange(0.0, maxTrim * 0.55);
            pocket = new Box(outer.X0, outer.Y0 + trimTop, lane, outer.Y1 - trimBottom);
            if (!pocket.Contains(corePoint) && pocket.X1 - pocket.X0 >= 48f && pocket.Y1 - pocket.Y0 >= 72f)
                return true;
        }

        float[] gaps =
        [
            DanmakuVineShamblerChompConstants.PocketClearPx,
            16f,
            8f,
            0f,
        ];
        foreach (var minGap in gaps)
        {
            if (TrySearchPocket(outer, forbidden, corePoint, minGap, out pocket))
                return true;
        }

        return false;
    }

    /// <summary>
    /// 在还能躲开站住的人、并且嘴边留在缺口里的前提下，挑面积最大的口袋。
    /// 上下同时贴边又不靠左时，缺口会断成两块，那种形状不要。
    /// </summary>
    private static bool TrySearchPocket(Box outer, List<Vector2> forbidden, Vector2 corePoint, float minGap, out Box pocket)
    {
        pocket = default;
        var width = outer.X1 - outer.X0;
        var height = outer.Y1 - outer.Y0;
        var minSize = 72f;
        var lip = width >= 140f ? (float)GD.RandRange(22.0, 40.0) : (float)GD.RandRange(14.0, 26.0);
        if (width - lip < minSize + 8f)
            lip = Mathf.Max(0f, width - (minSize + 8f));
        var right = outer.X1 - lip;
        var widths = CandidateLengths(right - outer.X0);
        var heights = CandidateLengths(height);
        var found = false;
        var bestArea = 0f;
        foreach (var tw in widths)
        {
            if (tw < minSize)
                continue;
            foreach (var th in heights)
            {
                if (th < minSize || tw > right - outer.X0 + 0.1f || th > height + 0.1f)
                    continue;

                float[] xs = [outer.X0, Mathf.Max(outer.X0, right - tw)];
                float[] ys = [outer.Y0, outer.Y1 - th];
                foreach (var ax in xs)
                {
                    foreach (var ay in ys)
                    {
                        var candidate = new Box(ax, ay, ax + tw, ay + th);
                        if (candidate.X1 > right + 0.6f || candidate.Y1 > outer.Y1 + 0.6f || candidate.X0 < outer.X0 - 0.6f || candidate.Y0 < outer.Y0 - 0.6f)
                            continue;

                        var touchLeft = Mathf.Abs(candidate.X0 - outer.X0) < 1.5f;
                        var touchTop = Mathf.Abs(candidate.Y0 - outer.Y0) < 1.5f;
                        var touchBottom = Mathf.Abs(candidate.Y1 - outer.Y1) < 1.5f;
                        if (!touchLeft && !touchTop && !touchBottom)
                            continue;
                        if (touchTop && touchBottom && !touchLeft)
                            continue;
                        if (outer.Contains(corePoint) && candidate.Contains(corePoint))
                            continue;

                        var mouth = new Vector2(outer.X1 - 8f, (outer.Y0 + outer.Y1) * 0.5f);
                        if (lip >= 12f && candidate.Contains(mouth))
                            continue;

                        var worst = WorstGap(candidate, forbidden);
                        if (worst < minGap)
                            continue;

                        var area = (candidate.X1 - candidate.X0) * (candidate.Y1 - candidate.Y0);
                        var roll = area * (0.78f + GD.Randf() * 0.22f);
                        var better = !found || roll > bestArea;
                        if (!better)
                            continue;

                        bestArea = roll;
                        pocket = candidate;
                        found = true;
                    }
                }
            }
        }

        return found;
    }

    private static List<float> CandidateLengths(float available)
    {
        var lengths = new List<float>(16);
        AddLength(lengths, available, available);
        AddLength(lengths, available - 16f, available);
        float[] steps = [320f, 300f, 280f, 260f, 240f, 220f, 200f, 180f, 160f, 140f, 120f, 104f, 96f, 88f, 80f, 72f];
        foreach (var step in steps)
            AddLength(lengths, step, available);
        return lengths;
    }

    private static void AddLength(List<float> lengths, float value, float available)
    {
        if (value < 71.9f || value > available + 0.1f)
            return;

        value = Mathf.Min(value, available);
        for (var i = 0; i < lengths.Count; i++)
        {
            if (Mathf.Abs(lengths[i] - value) <= 0.5f)
                return;
        }

        lengths.Add(value);
    }

    private static Box FallbackPocket(Box outer, List<Vector2> forbidden, Vector2 corePoint)
    {
        var width = outer.X1 - outer.X0;
        var height = outer.Y1 - outer.Y0;
        var lip = Mathf.Min(28f, Mathf.Max(0f, width - DanmakuVineShamblerChompConstants.PocketMinPx));
        var right = outer.X1 - lip;
        var best = new Box(outer.X0, outer.Y0, Mathf.Max(outer.X0 + 48f, right), outer.Y1);
        var bestScore = float.NegativeInfinity;
        float[] widths = [120f, 100f, 88f, 80f, 72f];
        float[] heights = [140f, 120f, 100f, 88f, 80f, 72f];
        foreach (var tw in widths)
        {
            if (tw > right - outer.X0 + 0.1f)
                continue;
            foreach (var th in heights)
            {
                if (th > height + 0.1f)
                    continue;

                float[] xs = [outer.X0, Mathf.Max(outer.X0, right - tw)];
                float[] ys = [outer.Y0, outer.Y1 - th];
                foreach (var ax in xs)
                {
                    foreach (var ay in ys)
                    {
                        var candidate = new Box(ax, ay, ax + tw, ay + th);
                        if (candidate.X1 > right + 0.1f || candidate.Y1 > outer.Y1 + 0.1f)
                            continue;
                        var touchLeft = Mathf.Abs(candidate.X0 - outer.X0) < 1.5f;
                        var touchTop = Mathf.Abs(candidate.Y0 - outer.Y0) < 1.5f;
                        var touchBottom = Mathf.Abs(candidate.Y1 - outer.Y1) < 1.5f;
                        if (!touchLeft && !touchTop && !touchBottom)
                            continue;
                        if (touchTop && touchBottom && !touchLeft)
                            continue;
                        if (outer.Contains(corePoint) && candidate.Contains(corePoint))
                            continue;
                        var mouth = new Vector2(outer.X1 - 8f, (outer.Y0 + outer.Y1) * 0.5f);
                        if (candidate.Contains(mouth) && lip >= 12f)
                            continue;

                        var score = WorstSigned(candidate, forbidden) + 0.05f * (tw + th);
                        if (score <= bestScore)
                            continue;

                        bestScore = score;
                        best = candidate;
                    }
                }
            }
        }

        return best;
    }

    private static float WorstGap(Box pocket, List<Vector2> forbidden)
    {
        var worst = float.PositiveInfinity;
        for (var i = 0; i < forbidden.Count; i++)
            worst = Mathf.Min(worst, pocket.Gap(forbidden[i]));
        return worst;
    }

    private static float WorstSigned(Box pocket, List<Vector2> forbidden)
    {
        var worst = float.PositiveInfinity;
        for (var i = 0; i < forbidden.Count; i++)
        {
            var point = forbidden[i];
            var gap = pocket.Gap(point);
            if (gap >= 0f)
            {
                worst = Mathf.Min(worst, gap);
                continue;
            }

            var inside = Mathf.Min(point.X - pocket.X0, pocket.X1 - point.X);
            inside = Mathf.Min(inside, Mathf.Min(point.Y - pocket.Y0, pocket.Y1 - point.Y));
            worst = Mathf.Min(worst, -Mathf.Max(0f, inside));
        }

        return worst;
    }

    private static Vector2[] PocketPolygon(Box outer, Box pocket, EdgeNoise noise)
    {
        var points = new List<Vector2>();
        AddEdge(points, new Vector2(pocket.X0, pocket.Y0), new Vector2(pocket.X1, pocket.Y0), pocket, noise, Wave(outer, pocket, horizontal: true, atStart: true), includeStart: true);
        AddEdge(points, new Vector2(pocket.X1, pocket.Y0), new Vector2(pocket.X1, pocket.Y1), pocket, noise, Wave(outer, pocket, horizontal: false, atStart: false), includeStart: false);
        AddEdge(points, new Vector2(pocket.X1, pocket.Y1), new Vector2(pocket.X0, pocket.Y1), pocket, noise, Wave(outer, pocket, horizontal: true, atStart: false), includeStart: false);
        AddEdge(points, new Vector2(pocket.X0, pocket.Y1), new Vector2(pocket.X0, pocket.Y0), pocket, noise, Wave(outer, pocket, horizontal: false, atStart: true), includeStart: false);
        return Dedupe(points);
    }

    private static Vector2[] ChunkPolygon(Box outer, Box pocket, EdgeNoise noise)
    {
        var touchLeft = Mathf.Abs(pocket.X0 - outer.X0) < 1.5f;
        var touchTop = Mathf.Abs(pocket.Y0 - outer.Y0) < 1.5f;
        var touchBottom = Mathf.Abs(pocket.Y1 - outer.Y1) < 1.5f;
        List<Vector2> points;
        if (touchLeft && touchTop && touchBottom)
        {
            var lane = new List<Vector2>();
            AddEdge(lane, new Vector2(pocket.X1, outer.Y0), new Vector2(pocket.X1, outer.Y1), pocket, noise, wave: true, includeStart: true);
            lane.Add(new Vector2(pocket.X1, outer.Y1));
            lane.Add(new Vector2(outer.X1, outer.Y1));
            lane.Add(new Vector2(outer.X1, outer.Y0));
            return Dedupe(lane);
        }

        if (touchLeft && touchTop)
        {
            points =
            [
                new Vector2(pocket.X1, outer.Y0),
                new Vector2(outer.X1, outer.Y0),
                new Vector2(outer.X1, outer.Y1),
                new Vector2(outer.X0, outer.Y1),
                new Vector2(outer.X0, pocket.Y1),
                new Vector2(pocket.X1, pocket.Y1),
            ];
            return WaveShared(points, pocket, noise);
        }

        if (touchLeft && touchBottom)
        {
            points =
            [
                new Vector2(outer.X0, outer.Y0),
                new Vector2(outer.X1, outer.Y0),
                new Vector2(outer.X1, outer.Y1),
                new Vector2(pocket.X1, outer.Y1),
                new Vector2(pocket.X1, pocket.Y0),
                new Vector2(outer.X0, pocket.Y0),
            ];
            return WaveShared(points, pocket, noise);
        }

        if (touchTop && !touchLeft)
        {
            points =
            [
                new Vector2(outer.X0, outer.Y0),
                new Vector2(pocket.X0, outer.Y0),
                new Vector2(pocket.X0, pocket.Y1),
                new Vector2(pocket.X1, pocket.Y1),
                new Vector2(pocket.X1, outer.Y0),
                new Vector2(outer.X1, outer.Y0),
                new Vector2(outer.X1, outer.Y1),
                new Vector2(outer.X0, outer.Y1),
            ];
            return WaveShared(points, pocket, noise);
        }

        if (touchBottom && !touchLeft)
        {
            points =
            [
                new Vector2(outer.X0, outer.Y0),
                new Vector2(outer.X1, outer.Y0),
                new Vector2(outer.X1, outer.Y1),
                new Vector2(pocket.X1, outer.Y1),
                new Vector2(pocket.X1, pocket.Y0),
                new Vector2(pocket.X0, pocket.Y0),
                new Vector2(pocket.X0, outer.Y1),
                new Vector2(outer.X0, outer.Y1),
            ];
            return WaveShared(points, pocket, noise);
        }

        points =
        [
            new Vector2(outer.X0, outer.Y0),
            new Vector2(outer.X1, outer.Y0),
            new Vector2(outer.X1, outer.Y1),
            new Vector2(outer.X0, outer.Y1),
            new Vector2(outer.X0, pocket.Y1),
            new Vector2(pocket.X1, pocket.Y1),
            new Vector2(pocket.X1, pocket.Y0),
            new Vector2(outer.X0, pocket.Y0),
        ];
        return WaveShared(points, pocket, noise);
    }

    private static bool Wave(Box outer, Box pocket, bool horizontal, bool atStart)
    {
        if (horizontal)
        {
            var y = atStart ? pocket.Y0 : pocket.Y1;
            var onOuter = Mathf.Abs(y - outer.Y0) < 1.5f || Mathf.Abs(y - outer.Y1) < 1.5f;
            return !onOuter;
        }

        var x = atStart ? pocket.X0 : pocket.X1;
        var onSide = Mathf.Abs(x - outer.X0) < 1.5f || Mathf.Abs(x - outer.X1) < 1.5f;
        return !onSide;
    }

    private static Vector2[] WaveShared(List<Vector2> ring, Box pocket, EdgeNoise noise)
    {
        var output = new List<Vector2>();
        for (var i = 0; i < ring.Count; i++)
        {
            var from = ring[i];
            var to = ring[(i + 1) % ring.Count];
            output.Add(from);
            if (SharesPocketEdge(from, to, pocket))
                AddEdge(output, from, to, pocket, noise, wave: true, includeStart: false);
        }

        return Dedupe(output);
    }

    private static bool SharesPocketEdge(Vector2 from, Vector2 to, Box pocket)
    {
        var sameX = Mathf.Abs(from.X - to.X) < 1.5f;
        var sameY = Mathf.Abs(from.Y - to.Y) < 1.5f;
        if (sameX == sameY)
            return false;

        return OnPocketEdge(from, pocket) && OnPocketEdge(to, pocket);
    }

    private static bool OnPocketEdge(Vector2 point, Box pocket)
    {
        var onX = Mathf.Abs(point.X - pocket.X0) < 1.5f || Mathf.Abs(point.X - pocket.X1) < 1.5f;
        var onY = Mathf.Abs(point.Y - pocket.Y0) < 1.5f || Mathf.Abs(point.Y - pocket.Y1) < 1.5f;
        var inX = point.X >= pocket.X0 - 1.5f && point.X <= pocket.X1 + 1.5f;
        var inY = point.Y >= pocket.Y0 - 1.5f && point.Y <= pocket.Y1 + 1.5f;
        return (onX && inY) || (onY && inX);
    }

    private readonly struct EdgeNoise(float phase, float amplitude)
    {
        internal float Phase { get; } = phase;

        internal float Amplitude { get; } = amplitude;
    }

    private static void AddEdge(List<Vector2> output, Vector2 from, Vector2 to, Box pocket, EdgeNoise noise, bool wave, bool includeStart)
    {
        if (includeStart)
            output.Add(from);
        if (wave && from.DistanceSquaredTo(to) >= 24f * 24f)
        {
            var tangent = (to - from).Normalized();
            var normal = new Vector2(-tangent.Y, tangent.X);
            var inward = new Vector2((pocket.X0 + pocket.X1) * 0.5f, (pocket.Y0 + pocket.Y1) * 0.5f) - (from + to) * 0.5f;
            if (normal.Dot(inward) < 0f)
                normal = -normal;

            const int steps = 6;
            for (var i = 1; i < steps; i++)
            {
                var t = i / (float)steps;
                var at = from.Lerp(to, t);
                var tooth = (Mathf.Sin(at.Y * 0.05f + noise.Phase) * 0.55f + Mathf.Sin(at.X * 0.04f + noise.Phase * 1.4f) * 0.45f)
                    * noise.Amplitude;
                output.Add(at + normal * tooth);
            }
        }

        output.Add(to);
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
