using Godot;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// 熟睡甲虫打鼾推力与出击切线。纯几何，供双端同一 seed 校验安全净宽。
/// </summary>
internal static class DanmakuSlumberingBeetlePlan
{
    internal const float HomeVisualScale = 0.30f;

    /// <summary>0.30 的 38%。蜷球残影 425px / 图集 0.399 ≈ 121px，落在 118～122。</summary>
    internal const float CurledVisualScale = 0.114f;

    internal const float CollisionDiameter = 94f;
    internal const float CollisionRadius = CollisionDiameter * 0.5f;
    internal const float VisualDiameter = 120f;
    internal const float SafeLane = 90f;
    internal const float FrameBorder = 12f;
    internal const float BallGraze = 3f;
    internal const float WaveGraze = 2f;
    internal const float WaveSeconds = 0.8f;
    internal const float WaveBandThickness = 40f;
    internal const float OpenPush = 36f;
    internal const float CrowdedPush = 12f;

    internal static float OutsidePadding => FrameBorder + VisualDiameter * 0.5f + 4f;
    internal static float ScaleRatio => CurledVisualScale / HomeVisualScale;

    internal static float SmearDiameter(float atlasScale = 0.399f, float smearPixels = 425f) =>
        smearPixels / atlasScale * CurledVisualScale;

    internal readonly record struct Cut(
        Vector2 From,
        Vector2 To,
        float EntryDistance,
        float ExitDistance,
        bool Horizontal,
        float Track,
        bool Positive);

    internal readonly record struct Lane(float Clearance, float Coverage)
    {
        internal bool Crosses => !float.IsNegativeInfinity(Clearance) && Coverage >= 0.55f;
        internal bool Safe => Crosses && Clearance >= SafeLane;
    }

    internal readonly record struct PlannedAttack(Cut First, float FirstClearance, Cut Second, float SecondClearance)
    {
        internal bool BothSafe => FirstClearance >= SafeLane && SecondClearance >= SafeLane;
        internal bool Staggered =>
            First.Horizontal != Second.Horizontal || Mathf.Abs(First.Track - Second.Track) >= 48f;
    }

    internal static Vector2[] BoxPolygon(Vector2 size) =>
    [
        Vector2.Zero,
        new(size.X, 0f),
        size,
        new(0f, size.Y),
    ];

    internal static PlannedAttack PlanCuts(IReadOnlyList<Vector2> polygon, Vector2 box, Random random)
    {
        var options = new List<Option>(48);
        Collect(polygon, box, horizontal: true, options);
        Collect(polygon, box, horizontal: false, options);
        var crossed = options.Where(option => option.Lane.Crosses).ToList();
        var safe = crossed.Where(option => option.Lane.Safe).ToList();
        if (safe.Count == 0)
            CollectRefuges(polygon, crossed, safe);
        var pool = safe.Count > 0 ? safe : crossed;
        if (pool.Count == 0)
        {
            var horizontal = MakeCut(box, true, box.Y * 0.5f, random.Next(2) == 0);
            var vertical = MakeCut(box, false, box.X * 0.5f, random.Next(2) == 0);
            return new PlannedAttack(
                horizontal, Measure(polygon, box, true, horizontal.Track).Clearance,
                vertical, Measure(polygon, box, false, vertical.Track).Clearance);
        }

        var first = pool[random.Next(pool.Count)];
        var rest = pool.Where(option => option.Horizontal != first.Horizontal).ToList();
        if (rest.Count == 0)
            rest = pool.Where(option => Mathf.Abs(option.Track - first.Track) >= 48f).ToList();
        if (rest.Count == 0)
            rest = pool.Where(option => Mathf.Abs(option.Track - first.Track) >= 16f).ToList();
        var second = rest.Count > 0 ? rest[random.Next(rest.Count)] : first;
        var positive = random.Next(2) == 0;
        var secondPositive = second.Horizontal == first.Horizontal ? !positive : random.Next(2) == 0;
        return new PlannedAttack(
            MakeCut(box, first.Horizontal, first.Track, positive), first.Lane.Clearance,
            MakeCut(box, second.Horizontal, second.Track, secondPositive), second.Lane.Clearance);
    }

    // Roll around the rim first, then line up on a live soul. A newly bitten
    // pocket can still offer a refuge even when a full escape lane is gone.
    internal static Cut Aim(IReadOnlyList<Vector2> wall, Vector2 box, Cut approach, Vector2 target)
    {
        var horizontal = approach.Horizontal;
        var span = horizontal ? box.Y : box.X;
        const float inset = CollisionRadius + 4f;
        if (span <= 2f * inset || wall.Count < 3)
            return approach;
        var track = Mathf.Clamp(horizontal ? target.Y : target.X, inset, span - inset);
        var lane = Measure(wall, box, horizontal, track);
        if (lane.Coverage > 0f && (lane.Safe || HasRefuge(wall, horizontal, track, 1f)
                || HasRefuge(wall, horizontal, track, -1f)))
            return MakeCut(box, horizontal, track, approach.Positive);
        return approach;
    }

    // One synchronized wall point encodes both the axis and the direction.
    internal static Cut FromImpactEdge(Vector2 box, Vector2 edge)
    {
        var horizontal = edge.X < 1f || edge.X > box.X - 1f;
        return MakeCut(box, horizontal, horizontal ? edge.Y : edge.X,
            horizontal ? edge.X > box.X * 0.5f : edge.Y > box.Y * 0.5f);
    }

    // Once Silk has removed several edges, a full-width clear lane may be
    // impossible. Keep the outermost cuts that still leave a 90×90 refuge.
    private static void CollectRefuges(IReadOnlyList<Vector2> polygon, List<Option> crossed, List<Option> safe)
    {
        foreach (var group in crossed.GroupBy(option => option.Horizontal))
        {
            var sorted = group.OrderBy(option => option.Track).ToArray();
            Check(sorted[0], 1f);
            Check(sorted[^1], -1f);
        }

        void Check(Option option, float sign)
        {
            if (HasRefuge(polygon, option.Horizontal, option.Track, sign))
                safe.Add(option with { Lane = new Lane(SafeLane, option.Lane.Coverage) });
        }
    }

    private static bool HasRefuge(IReadOnlyList<Vector2> polygon, bool horizontal, float track, float sign)
    {
        float Distance(Vector2 p) => sign * ((horizontal ? p.Y : p.X) - track) - CollisionRadius;
        var side = new List<Vector2>(polygon.Count + 2);
        var previous = polygon[^1];
        var a = Distance(previous);
        foreach (var point in polygon)
        {
            var b = Distance(point);
            if ((a < 0f) != (b < 0f))
                side.Add(previous.Lerp(point, a / (a - b)));
            if (b >= 0f)
                side.Add(point);
            previous = point;
            a = b;
        }

        return DanmakuBowlbugBiteGeometry.FitsSquare(side, SafeLane);
    }

    internal static Lane Measure(IReadOnlyList<Vector2> polygon, Vector2 box, bool horizontal, float track)
    {
        var span = horizontal ? box.X : box.Y;
        if (span < 1f || polygon.Count < 3)
            return new Lane(float.NegativeInfinity, 0f);

        var worstA = float.PositiveInfinity;
        var worstB = float.PositiveInfinity;
        var samples = 0;
        var inside = 0;
        const float step = 12f;
        for (var sample = step * 0.5f; sample < span; sample += step)
        {
            samples++;
            var point = horizontal ? new Vector2(sample, track) : new Vector2(track, sample);
            if (!DanmakuVineShamblerChompGeometry.ContainsPoint(polygon, point))
                continue;

            inside++;
            var towardA = horizontal ? Vector2.Up : Vector2.Left;
            var towardB = horizontal ? Vector2.Down : Vector2.Right;
            var crossSpan = horizontal ? box.Y : box.X;
            worstA = Mathf.Min(worstA, DistanceInside(polygon, point, towardA, crossSpan) - CollisionRadius);
            worstB = Mathf.Min(worstB, DistanceInside(polygon, point, towardB, crossSpan) - CollisionRadius);
        }

        var coverage = samples == 0 ? 0f : inside / (float)samples;
        if (inside == 0 || coverage < 0.55f)
            return new Lane(float.NegativeInfinity, coverage);
        return new Lane(Mathf.Max(worstA, worstB), coverage);
    }

    internal static Cut MakeCut(Vector2 box, bool horizontal, float track, bool positive)
    {
        Edges(box, out var left, out var top, out var right, out var bottom, out var width, out var height);
        if (horizontal)
        {
            var y = Mathf.Clamp(track, 0f, box.Y);
            var towardRight = width + (y - top);
            var towardLeft = width + height + width + (bottom - y);
            var entry = positive ? towardLeft : towardRight;
            var exit = positive ? towardRight : towardLeft;
            return new Cut(PointOnPerimeter(box, entry), PointOnPerimeter(box, exit), entry, exit, true, y, positive);
        }

        var x = Mathf.Clamp(track, 0f, box.X);
        var towardDown = width + height + (right - x);
        var towardUp = x - left;
        var entryVertical = positive ? towardUp : towardDown;
        var exitVertical = positive ? towardDown : towardUp;
        return new Cut(
            PointOnPerimeter(box, entryVertical), PointOnPerimeter(box, exitVertical),
            entryVertical, exitVertical, false, x, positive);
    }

    internal static float PerimeterLength(Vector2 box)
    {
        Edges(box, out _, out _, out _, out _, out var width, out var height);
        return 2f * (width + height);
    }

    internal static Vector2 PointOnPerimeter(Vector2 box, float distance)
    {
        Edges(box, out var left, out var top, out var right, out var bottom, out var width, out var height);
        var along = PositiveMod(distance, 2f * (width + height));
        if (along < width)
            return new Vector2(left + along, top);
        along -= width;
        if (along < height)
            return new Vector2(right, top + along);
        along -= height;
        if (along < width)
            return new Vector2(right - along, bottom);
        along -= width;
        return new Vector2(left, bottom - along);
    }

    internal static float NearestPerimeterDistance(Vector2 box, Vector2 point)
    {
        Edges(box, out var left, out var top, out var right, out var bottom, out var width, out var height);
        var x = Mathf.Clamp(point.X, left, right);
        var y = Mathf.Clamp(point.Y, top, bottom);
        var toLeft = x - left;
        var toRight = right - x;
        var toTop = y - top;
        var toBottom = bottom - y;
        if (toTop <= toBottom && toTop <= toLeft && toTop <= toRight)
            return x - left;
        if (toRight <= toLeft && toRight <= toBottom)
            return width + (y - top);
        if (toBottom <= toLeft)
            return width + height + (right - x);
        return width + height + width + (bottom - y);
    }

    internal static bool ChooseClockwise(float from, float to, float perimeter)
    {
        if (perimeter <= 0.001f)
            return true;
        var clockwise = PositiveMod(to - from, perimeter);
        return clockwise <= perimeter - clockwise;
    }

    internal static float ArcLength(float from, float to, bool clockwise, float perimeter) =>
        clockwise ? PositiveMod(to - from, perimeter) : PositiveMod(from - to, perimeter);

    internal static Vector2 ArcPoint(Vector2 box, float from, float to, bool clockwise, float t)
    {
        var perimeter = PerimeterLength(box);
        var length = ArcLength(from, to, clockwise, perimeter);
        var distance = clockwise ? from + length * t : from - length * t;
        return PointOnPerimeter(box, distance);
    }

    internal static bool SegmentEntersBox(Vector2 box, Vector2 from, Vector2 to)
    {
        var rect = new Rect2(Vector2.Zero, box);
        for (var i = 1; i < 8; i++)
        {
            if (rect.HasPoint(from.Lerp(to, i / 8f)))
                return true;
        }

        return false;
    }

    internal static (Vector2 Start, Vector2 End) InteriorSegment(Cut cut, Vector2 box)
    {
        var end = ImpactEdge(cut, box);
        return (end + Inward(cut) * (cut.Horizontal ? box.X : box.Y), end);
    }

    internal static Vector2 ImpactEdge(Cut cut, Vector2 box)
    {
        if (cut.Horizontal)
            return new Vector2(cut.To.X >= cut.From.X ? box.X : 0f, Mathf.Clamp(cut.Track, 0f, box.Y));
        return new Vector2(Mathf.Clamp(cut.Track, 0f, box.X), cut.To.Y >= cut.From.Y ? box.Y : 0f);
    }

    internal static Vector2 Inward(Cut cut)
    {
        var delta = cut.From - cut.To;
        return delta.LengthSquared() < 0.001f ? Vector2.Left : delta.Normalized();
    }

    internal static Vector2 ImpactPoint(IReadOnlyList<Vector2> polygon, Vector2 box, Cut cut)
    {
        var edge = ImpactEdge(cut, box);
        var inward = Inward(cut);
        var span = cut.Horizontal ? box.X : box.Y;
        for (var distance = 8f; distance < span; distance += 8f)
        {
            var point = edge + inward * distance;
            if (!DanmakuVineShamblerChompGeometry.ContainsPoint(polygon, point))
                continue;
            // Keep the flash inside the newly chewed border.
            var inset = point + inward * 16f;
            return DanmakuVineShamblerChompGeometry.ContainsPoint(polygon, inset) ? inset : point;
        }

        return edge + inward * 10f;
    }

    internal static float WaveTravel(float t) => Smooth(Mathf.Clamp(t / 0.72f, 0f, 1f));

    internal static float WaveFade(float t) => Smooth(Mathf.Clamp((t - 0.28f) / 0.72f, 0f, 1f));

    internal static Rect2 WaveBand(Rect2 box, bool fromRight, float t)
    {
        var travel = WaveTravel(t);
        var span = Mathf.Max(0f, box.Size.X - WaveBandThickness);
        var x = fromRight
            ? box.End.X - WaveBandThickness - span * travel
            : box.Position.X + span * travel;
        return new Rect2(x, box.Position.Y, WaveBandThickness, box.Size.Y);
    }

    internal static Rect2 WaveBody(Rect2 box, bool fromRight, float t)
    {
        var band = WaveBand(box, fromRight, t);
        if (fromRight)
            return new Rect2(band.End.X, box.Position.Y, Mathf.Max(0f, box.End.X - band.End.X), box.Size.Y);
        return new Rect2(box.Position.X, box.Position.Y, Mathf.Max(0f, band.Position.X - box.Position.X), box.Size.Y);
    }

    /// <summary>向左推一小段。已贴着危险区、或再推就会进入危险区 / 越出可玩区时停住。</summary>
    internal static float PushLeft(
        Rect2 soul, float requested, IReadOnlyList<Rect2> hazards, IReadOnlyList<Vector2>? polygon, Rect2 bounds)
    {
        if (requested <= 0.01f || Hits(soul, hazards))
            return 0f;
        if (Fits(soul, requested, hazards, polygon, bounds))
            return requested;

        var lo = 0f;
        var hi = requested;
        for (var i = 0; i < 10; i++)
        {
            var mid = (lo + hi) * 0.5f;
            if (Fits(soul, mid, hazards, polygon, bounds))
                lo = mid;
            else
                hi = mid;
        }

        return lo;
    }

    internal static float Smooth(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    internal static float PositiveMod(float value, float period)
    {
        if (period <= 0.0001f)
            return 0f;
        var mod = value % period;
        return mod < 0f ? mod + period : mod;
    }

    private readonly record struct Option(bool Horizontal, float Track, Lane Lane);

    private static void Collect(IReadOnlyList<Vector2> polygon, Vector2 box, bool horizontal, List<Option> options)
    {
        var length = horizontal ? box.Y : box.X;
        var min = CollisionRadius + 8f;
        var max = length - CollisionRadius - 8f;
        if (max < min)
            return;

        for (var track = min; track <= max + 0.01f; track += 16f)
        {
            var lane = Measure(polygon, box, horizontal, track);
            if (lane.Crosses)
                options.Add(new Option(horizontal, track, lane));
        }
    }

    private static void Edges(
        Vector2 box, out float left, out float top, out float right, out float bottom, out float width, out float height)
    {
        var pad = OutsidePadding;
        left = -pad;
        top = -pad;
        right = box.X + pad;
        bottom = box.Y + pad;
        width = right - left;
        height = bottom - top;
    }

    private static float DistanceInside(IReadOnlyList<Vector2> polygon, Vector2 origin, Vector2 direction, float max)
    {
        if (!DanmakuVineShamblerChompGeometry.ContainsPoint(polygon, origin))
            return 0f;

        // A tooth can put the ray back inside the arena beyond its first exit.
        // Binary search on point containment would then count the gap as safe.
        var distance = max;
        for (var i = 0; i < polygon.Count; i++)
        {
            var a = polygon[i];
            var edge = polygon[(i + 1) % polygon.Count] - a;
            var denominator = direction.Cross(edge);
            if (Mathf.Abs(denominator) < 0.0001f)
                continue;
            var delta = a - origin;
            var u = delta.Cross(direction) / denominator;
            var t = delta.Cross(edge) / denominator;
            if (u >= 0f && u <= 1f && t >= 0f)
                distance = Mathf.Min(distance, t);
        }

        return distance;
    }

    private static bool Hits(Rect2 soul, IReadOnlyList<Rect2> hazards)
    {
        for (var i = 0; i < hazards.Count; i++)
        {
            if (soul.Intersects(hazards[i], includeBorders: true))
                return true;
        }

        return false;
    }

    private static bool Fits(
        Rect2 soul, float step, IReadOnlyList<Rect2> hazards, IReadOnlyList<Vector2>? polygon, Rect2 bounds)
    {
        var moved = new Rect2(soul.Position + new Vector2(-step, 0f), soul.Size);
        if (moved.Position.X < bounds.Position.X - 0.05f || moved.End.X > bounds.End.X + 0.05f
            || moved.Position.Y < bounds.Position.Y - 0.05f || moved.End.Y > bounds.End.Y + 0.05f)
            return false;

        if (polygon is { Count: >= 3 })
        {
            if (!DanmakuVineShamblerChompGeometry.ContainsPoint(polygon, moved.GetCenter()))
                return false;

            const float inset = 1f;
            Vector2[] corners =
            [
                moved.Position + new Vector2(inset, inset),
                new(moved.End.X - inset, moved.Position.Y + inset),
                moved.End - new Vector2(inset, inset),
                new(moved.Position.X + inset, moved.End.Y - inset),
            ];
            for (var i = 0; i < corners.Length; i++)
            {
                if (!DanmakuVineShamblerChompGeometry.ContainsPoint(polygon, corners[i]))
                    return false;
            }
        }

        return !Hits(moved, hazards);
    }
}
