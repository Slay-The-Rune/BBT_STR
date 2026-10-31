using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// 蛇行扼杀者的重击双藤和甩动蛇尾。颜色走 <see cref="DanmakuSnakeSkin"/>，不借用绿色藤。
/// </summary>
internal static class DanmakuSlitheringStranglerBullets
{
    internal const string ThwackTypeId = "strangler_thwack";

    internal const string TailTypeId = "strangler_tail";

    /// <summary>前缘穿过框宽的时间。身子更长，整段离场还要再加上身长。</summary>
    internal const float ThwackCrossSeconds = 0.48f;

    /// <summary>横着的一截红双藤。太短会看成色块。</summary>
    internal static readonly Vector2 ThwackSize = new(188f, 30f);

    internal const float TailSweepDegrees = 90f;

    /// <summary>先把尾巴亮在起始边上，人能看清要扫的那一角。</summary>
    internal const float TailWindupSeconds = 0.55f;

    /// <summary>90° 用慢起慢收扫完，不弹一下就没。</summary>
    internal const float TailSweepSeconds = 1.05f;

    /// <summary>扫到终点停一下，勾着的伙伴还在尾尖上。</summary>
    internal const float TailRecoverSeconds = 0.4f;

    /// <summary>判定半宽。画出来的根部更粗，边缘留给擦弹。</summary>
    internal const float TailHalfWidth = 12f;

    private const int ThwackSamples = 18;

    private static Curve? _thwackTaper;

    private static Curve? _tailTaper;

    internal static DanmakuBullet CreateThwack(Vector2 topLeft, Vector2 velocity, int damage) =>
        new()
        {
            TypeId = ThwackTypeId,
            Position = topLeft,
            Velocity = velocity,
            VisualSize = ThwackSize,
            HitboxSize = ThwackSize,
            TexturePath = string.Empty,
            GrazePoints = 2f,
            Indestructible = false,
            Damage = damage,
        };

    internal static Control CreateThwackVisual(DanmakuBullet data)
    {
        var node = new Control
        {
            Name = $"Bullet_{ThwackTypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = data.VisualSize,
            Size = data.VisualSize,
            Position = data.Position,
        };
        node.AddChildSafely(MakeThwackLine("Glow", 22f, DanmakuSnakeSkin.Glow, textured: false, z: 1));
        node.AddChildSafely(MakeThwackLine("StrandA", 12f, DanmakuSnakeSkin.Body, textured: true, z: 2));
        node.AddChildSafely(MakeThwackLine("StrandB", 11f, DanmakuSnakeSkin.Mate, textured: true, z: 3));
        SyncThwack(node, data);
        return node;
    }

    internal static void SyncThwack(Control node, DanmakuBullet data)
    {
        node.Position = data.Position;
        node.Size = data.VisualSize;
        var phase = Time.GetTicksMsec() / 1000f * 4.6f;
        var travelRight = data.Velocity.X >= 0f;
        if (node.GetNodeOrNull<Line2D>("Glow") is { } glow)
            FillThwackStrand(glow, data.VisualSize, phase, 0f, 0f, travelRight);
        if (node.GetNodeOrNull<Line2D>("StrandA") is { } strandA)
            FillThwackStrand(strandA, data.VisualSize, phase, 1f, 6.4f, travelRight);
        if (node.GetNodeOrNull<Line2D>("StrandB") is { } strandB)
            FillThwackStrand(strandB, data.VisualSize, phase, -1f, 6.4f, travelRight);
    }

    internal static DanmakuBullet CreateTail(
        Vector2 pivot,
        float startDegrees,
        float sweepDegrees,
        float length,
        int damage)
    {
        return new DanmakuBullet
        {
            TypeId = TailTypeId,
            Position = pivot,
            Velocity = Vector2.Zero,
            VisualSize = new Vector2(length, TailHalfWidth * 2f),
            HitboxSize = new Vector2(length, TailHalfWidth * 2f),
            TexturePath = string.Empty,
            GrazePoints = 3f,
            Indestructible = true,
            Damage = damage,
            SlitheringStranglerRuntime = new DanmakuSlitheringStranglerRuntime
            {
                Pivot = pivot,
                StartDegrees = startDegrees,
                SweepDegrees = sweepDegrees,
                Length = length,
                Angle = startDegrees,
                TipAngle = startDegrees,
            },
        };
    }

    internal static bool CanDamage(DanmakuBullet bullet) =>
        bullet.SlitheringStranglerRuntime is { Hot: true } && bullet.Damage > 0;

    internal static bool Tick(DanmakuBullet bullet, float delta)
    {
        var runtime = bullet.SlitheringStranglerRuntime;
        if (runtime == null)
            return true;

        runtime.Elapsed += delta;
        var windup = TailWindupSeconds;
        var sweep = TailSweepSeconds;
        var total = windup + sweep + TailRecoverSeconds;
        if (runtime.Elapsed < windup)
        {
            var u = Mathf.Clamp(runtime.Elapsed / windup, 0f, 1f);
            var cock = Mathf.Sin(u * Mathf.Pi) * 7f;
            runtime.Angle = runtime.StartDegrees - SweepSign(runtime) * cock;
            runtime.Hot = false;
        }
        else if (runtime.Elapsed < windup + sweep)
        {
            if (!runtime.Hot)
                DanmakuCombatSounds.PlayWideSlashLow(0.58f);

            var along = Heavy((runtime.Elapsed - windup) / sweep);
            runtime.Angle = runtime.StartDegrees + runtime.SweepDegrees * along;
            runtime.Hot = true;
        }
        else if (runtime.Elapsed < total)
        {
            runtime.Angle = runtime.StartDegrees + runtime.SweepDegrees;
            runtime.Hot = false;
        }
        else
        {
            runtime.Visual?.Dispose();
            return true;
        }

        var follow = 1f - Mathf.Exp(-7.2f * delta);
        runtime.TipAngle = Mathf.Lerp(runtime.TipAngle, runtime.Angle, follow);
        BuildSpine(runtime);
        FitBounds(bullet, runtime);
        return false;
    }

    internal static bool TouchesSoul(DanmakuBullet bullet, Rect2 soulHitbox)
    {
        if (bullet.SlitheringStranglerRuntime is not { Hot: true } runtime)
            return false;

        return SpineHits(runtime, soulHitbox, TailHalfWidth);
    }

    internal static bool TouchesGraze(DanmakuBullet bullet, Rect2 mask)
    {
        if (bullet.SlitheringStranglerRuntime is not { } runtime)
            return false;

        return SpineHits(runtime, mask, TailHalfWidth + 7f);
    }

    internal static Control CreateTailVisual(DanmakuBullet data)
    {
        var node = new Control
        {
            Name = $"Bullet_{TailTypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var visual = new TailVisual(node);
        if (data.SlitheringStranglerRuntime is { } runtime)
        {
            runtime.Visual = visual;
            BuildSpine(runtime);
        }

        SyncTail(data);
        return node;
    }

    internal static void SyncTail(DanmakuBullet data)
    {
        if (data.SlitheringStranglerRuntime is not { } runtime || runtime.Visual == null)
            return;

        if (runtime.SpineCount < 2)
            BuildSpine(runtime);

        var visual = runtime.Visual;
        var count = runtime.SpineCount;
        CopyPoints(visual.Shadow, runtime.Spine, count, new Vector2(3f, 4f));
        CopyPoints(visual.Body, runtime.Spine, count, Vector2.Zero);
        FillBelly(visual.Belly, runtime);
        visual.RootNub.Position = runtime.Pivot;
        FillArc(runtime, visual.Arc);

        var fade = TailFade(runtime);
        var tint = new Color(1f, 1f, 1f, fade);
        visual.Shadow.Modulate = tint;
        visual.Body.Modulate = tint;
        visual.Belly.Modulate = tint;
        visual.RootNub.Modulate = tint;
        var arcAlpha = ArcAlpha(runtime) * fade;
        visual.Arc.Visible = arcAlpha > 0.03f;
        visual.Arc.Modulate = new Color(1f, 1f, 1f, arcAlpha);
    }

    /// <summary>离锚点最近的框角，扫框内侧的 90°。顺逆由这一角的两条边决定。</summary>
    internal static void PlanCornerSweep(
        Rect2 bounds,
        Vector2? anchor,
        out Vector2 pivot,
        out float startDegrees,
        out float sweepDegrees,
        out float length)
    {
        var outside = 8f;
        var corners = new (Vector2 Pos, float Start, float Sweep)[]
        {
            (new Vector2(bounds.Position.X - outside, bounds.Position.Y - outside), 0f, TailSweepDegrees),
            (new Vector2(bounds.End.X + outside, bounds.Position.Y - outside), 180f, -TailSweepDegrees),
            (new Vector2(bounds.Position.X - outside, bounds.End.Y + outside), 0f, -TailSweepDegrees),
            (new Vector2(bounds.End.X + outside, bounds.End.Y + outside), 180f, TailSweepDegrees),
        };

        var home = anchor ?? new Vector2(bounds.GetCenter().X, bounds.Position.Y - 40f);
        var best = 0;
        var bestScore = float.MaxValue;
        for (var i = 0; i < corners.Length; i++)
        {
            var score = home.DistanceSquaredTo(corners[i].Pos);
            if (score >= bestScore)
                continue;

            bestScore = score;
            best = i;
        }

        pivot = corners[best].Pos;
        startDegrees = corners[best].Start;
        sweepDegrees = corners[best].Sweep;
        length = Mathf.Min(bounds.Size.X, bounds.Size.Y) * 0.92f;
    }

    /// <summary>勾伙伴的那一点：尾尖的钩，不是直线端点。</summary>
    internal static bool TryGetTip(DanmakuBullet bullet, out Vector2 tip)
    {
        if (bullet.SlitheringStranglerRuntime is not { } runtime)
        {
            tip = default;
            return false;
        }

        if (runtime.SpineCount < 2)
            BuildSpine(runtime);

        tip = runtime.Spine[runtime.SpineCount - 1];
        return true;
    }

    private static void BuildSpine(DanmakuSlitheringStranglerRuntime runtime)
    {
        var count = runtime.Spine.Length;
        var last = count - 1;
        var hookSign = SweepSign(runtime);
        const float hookStart = 0.8f;
        for (var i = 0; i < count; i++)
        {
            var t = i / (float)last;
            var ang = Mathf.Lerp(runtime.Angle, runtime.TipAngle, t * t);
            var along = t;
            var hook = 0f;
            if (t > hookStart)
            {
                var u = (t - hookStart) / (1f - hookStart);
                along = hookStart + (1f - hookStart) * (1f - 0.55f * u * u);
                hook = hookSign * 78f * u * u;
            }

            var dir = Vector2.Right.Rotated(Mathf.DegToRad(ang + hook));
            runtime.Spine[i] = runtime.Pivot + dir * (runtime.Length * along);
        }

        runtime.SpineCount = count;
    }

    private static void FitBounds(DanmakuBullet bullet, DanmakuSlitheringStranglerRuntime runtime)
    {
        var min = runtime.Spine[0];
        var max = runtime.Spine[0];
        for (var i = 1; i < runtime.SpineCount; i++)
        {
            var point = runtime.Spine[i];
            min = new Vector2(Mathf.Min(min.X, point.X), Mathf.Min(min.Y, point.Y));
            max = new Vector2(Mathf.Max(max.X, point.X), Mathf.Max(max.Y, point.Y));
        }

        bullet.Position = min;
        var extent = max - min;
        bullet.HitboxSize = new Vector2(Mathf.Max(extent.X, 8f), Mathf.Max(extent.Y, 8f));
        bullet.VisualSize = bullet.HitboxSize;
    }

    private static bool SpineHits(DanmakuSlitheringStranglerRuntime runtime, Rect2 rect, float padding)
    {
        if (runtime.SpineCount < 2)
            BuildSpine(runtime);

        for (var i = 0; i < runtime.SpineCount - 1; i++)
        {
            if (SegmentHits(runtime.Spine[i], runtime.Spine[i + 1], rect, padding))
                return true;
        }

        return false;
    }

    private static void FillThwackStrand(
        Line2D line,
        Vector2 size,
        float phase,
        float sign,
        float amplitude,
        bool travelRight)
    {
        var points = new Vector2[ThwackSamples];
        var last = ThwackSamples - 1;
        var mid = size.Y * 0.5f;
        var x0 = travelRight ? 1f : Mathf.Max(2f, size.X - 1f);
        var x1 = travelRight ? Mathf.Max(2f, size.X - 1f) : 1f;
        const float turns = 2.35f;
        for (var i = 0; i < ThwackSamples; i++)
        {
            var t = i / (float)last;
            var wave = amplitude <= 0f
                ? 0f
                : Mathf.Sin(t * turns * Mathf.Tau + phase) * amplitude * sign;
            points[i] = new Vector2(Mathf.Lerp(x0, x1, t), mid + wave);
        }

        line.Points = points;
    }

    private static void FillBelly(Line2D line, DanmakuSlitheringStranglerRuntime runtime)
    {
        var count = runtime.SpineCount;
        if (count < 2)
        {
            line.Visible = false;
            return;
        }

        var sign = -SweepSign(runtime);
        var points = new Vector2[count];
        var last = count - 1;
        for (var i = 0; i < count; i++)
        {
            var prev = runtime.Spine[Math.Max(0, i - 1)];
            var next = runtime.Spine[Math.Min(last, i + 1)];
            var tangent = next - prev;
            var length = tangent.Length();
            var normal = length > 0.001f ? new Vector2(-tangent.Y, tangent.X) / length : Vector2.Down;
            points[i] = runtime.Spine[i] + normal * (3.6f * sign);
        }

        line.Visible = true;
        line.Points = points;
    }

    private static void FillArc(DanmakuSlitheringStranglerRuntime runtime, Line2D line)
    {
        const int samples = 18;
        var points = new Vector2[samples];
        var last = samples - 1;
        var radius = runtime.Length * 0.64f;
        for (var i = 0; i < samples; i++)
        {
            var t = i / (float)last;
            var ang = runtime.StartDegrees + runtime.SweepDegrees * t;
            points[i] = runtime.Pivot + Vector2.Right.Rotated(Mathf.DegToRad(ang)) * radius;
        }

        line.Points = points;
    }

    private static void CopyPoints(Line2D line, Vector2[] source, int count, Vector2 offset)
    {
        if (count < 2)
        {
            line.Visible = false;
            return;
        }

        var copy = new Vector2[count];
        for (var i = 0; i < count; i++)
            copy[i] = source[i] + offset;

        line.Visible = true;
        line.Points = copy;
    }

    private static float TailFade(DanmakuSlitheringStranglerRuntime runtime)
    {
        var total = TailWindupSeconds + TailSweepSeconds + TailRecoverSeconds;
        var left = total - runtime.Elapsed;
        if (left >= 0.12f)
            return 1f;

        return Mathf.Clamp(left / 0.12f, 0f, 1f);
    }

    private static float ArcAlpha(DanmakuSlitheringStranglerRuntime runtime)
    {
        if (runtime.Elapsed < TailWindupSeconds)
            return 0.82f;

        var into = runtime.Elapsed - TailWindupSeconds;
        var fade = TailSweepSeconds * 0.42f;
        if (into >= fade)
            return 0f;

        return 0.82f * (1f - into / fade);
    }

    private static float SweepSign(DanmakuSlitheringStranglerRuntime runtime)
    {
        var sign = Mathf.Sign(runtime.SweepDegrees);
        return sign == 0f ? 1f : sign;
    }

    /// <summary>慢起、中段才加快、扫到边再停。直着匀速扫没有重量。</summary>
    private static float Heavy(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        return t < 0.5f
            ? 4f * t * t * t
            : 1f - Mathf.Pow(-2f * t + 2f, 3f) * 0.5f;
    }

    private static bool SegmentHits(Vector2 a, Vector2 b, Rect2 rect, float padding)
    {
        var box = new Rect2(
            rect.Position - new Vector2(padding, padding),
            rect.Size + new Vector2(padding * 2f, padding * 2f));
        const int samples = 8;
        for (var i = 0; i <= samples; i++)
        {
            if (box.HasPoint(a.Lerp(b, i / (float)samples)))
                return true;
        }

        return false;
    }

    private static Line2D MakeThwackLine(string name, float width, Color color, bool textured, int z)
    {
        var line = new Line2D
        {
            Name = name,
            Width = width,
            DefaultColor = color,
            JointMode = Line2D.LineJointMode.Round,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
            Antialiased = true,
            WidthCurve = ThwackTaper(),
            ZIndex = z,
        };
        if (textured)
            PaintScales(line);
        return line;
    }

    private static Line2D MakeTailLine(string name, float width, Color color, bool textured, int z, bool tapered)
    {
        var line = new Line2D
        {
            Name = name,
            Width = width,
            DefaultColor = color,
            JointMode = Line2D.LineJointMode.Round,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
            Antialiased = true,
            ZIndex = z,
        };
        if (tapered)
            line.WidthCurve = TailTaper();
        if (textured)
            PaintScales(line);
        return line;
    }

    private static void PaintScales(Line2D line)
    {
        line.Texture = DanmakuSnakeSkin.Scales;
        line.TextureMode = Line2D.LineTextureMode.Tile;
        line.TextureFilter = CanvasItem.TextureFilterEnum.Linear;
        line.TextureRepeat = CanvasItem.TextureRepeatEnum.Enabled;
    }

    private static Curve ThwackTaper()
    {
        if (_thwackTaper != null && GodotObject.IsInstanceValid(_thwackTaper))
            return _thwackTaper;

        var curve = new Curve();
        curve.AddPoint(new Vector2(0f, 0.28f));
        curve.AddPoint(new Vector2(0.14f, 1f));
        curve.AddPoint(new Vector2(0.86f, 1f));
        curve.AddPoint(new Vector2(1f, 0.28f));
        _thwackTaper = curve;
        return curve;
    }

    private static Curve TailTaper()
    {
        if (_tailTaper != null && GodotObject.IsInstanceValid(_tailTaper))
            return _tailTaper;

        var curve = new Curve();
        curve.AddPoint(new Vector2(0f, 1f));
        curve.AddPoint(new Vector2(0.45f, 0.82f));
        curve.AddPoint(new Vector2(0.78f, 0.46f));
        curve.AddPoint(new Vector2(1f, 0.7f));
        _tailTaper = curve;
        return curve;
    }

    private static Polygon2D MakeNub()
    {
        const int n = 14;
        const float radius = 10f;
        var points = new Vector2[n];
        for (var i = 0; i < n; i++)
        {
            var angle = i / (float)n * Mathf.Tau;
            points[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }

        return new Polygon2D
        {
            Name = "RootNub",
            Color = DanmakuSnakeSkin.Mate,
            Polygon = points,
            ZIndex = 2,
        };
    }

    internal sealed class TailVisual
    {
        internal Line2D Arc { get; }

        internal Line2D Shadow { get; }

        internal Line2D Body { get; }

        internal Line2D Belly { get; }

        internal Polygon2D RootNub { get; }

        internal TailVisual(Control root)
        {
            Arc = MakeTailLine("Arc", 3.4f, DanmakuSnakeSkin.Arc, textured: false, z: 0, tapered: false);
            Shadow = MakeTailLine("Shadow", 40f, DanmakuSnakeSkin.Shadow, textured: false, z: 1, tapered: true);
            Body = MakeTailLine("Body", 32f, DanmakuSnakeSkin.Body, textured: true, z: 3, tapered: true);
            Belly = MakeTailLine("Belly", 11f, DanmakuSnakeSkin.Belly, textured: true, z: 4, tapered: true);
            RootNub = MakeNub();
            root.AddChildSafely(Arc);
            root.AddChildSafely(Shadow);
            root.AddChildSafely(RootNub);
            root.AddChildSafely(Body);
            root.AddChildSafely(Belly);
        }

        internal void Dispose()
        {
            Free(Arc);
            Free(Shadow);
            Free(Body);
            Free(Belly);
            if (GodotObject.IsInstanceValid(RootNub))
                RootNub.QueueFree();
        }

        private static void Free(Line2D line)
        {
            if (GodotObject.IsInstanceValid(line))
                line.QueueFree();
        }
    }
}

internal sealed class DanmakuSlitheringStranglerRuntime
{
    internal Vector2 Pivot { get; init; }

    internal float StartDegrees { get; init; }

    internal float SweepDegrees { get; init; }

    internal float Length { get; init; }

    internal float Angle { get; set; }

    /// <summary>尾尖跟着根走，但慢半拍，扫起来才有拖重。</summary>
    internal float TipAngle { get; set; }

    internal float Elapsed { get; set; }

    internal bool Hot { get; set; }

    internal Vector2[] Spine { get; } = new Vector2[22];

    internal int SpineCount { get; set; }

    internal DanmakuSlitheringStranglerBullets.TailVisual? Visual { get; set; }
}
