using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// 蛇行扼杀者的重击横条和甩动尾巴。
/// 藤蔓本体仍走紧绕藤蔓那套，这里不另画一套藤。
/// </summary>
internal static class DanmakuSlitheringStranglerBullets
{
    internal const string ThwackTypeId = "strangler_thwack";

    internal const string TailTypeId = "strangler_tail";

    /// <summary>摘要没写横条多快。大约三分之一秒穿过框。</summary>
    internal const float ThwackCrossSeconds = 0.32f;

    internal static readonly Vector2 ThwackSize = new(42f, 16f);

    /// <summary>摘要写约扫 90°。半径取框短边，扫的是离怪物最近那个角朝框内的一象限。</summary>
    internal const float TailSweepDegrees = 90f;

    /// <summary>尾巴先亮出来再扫。摘要没写这段空档，取得短，好让人看见起扫的边。</summary>
    internal const float TailWindupSeconds = 0.2f;

    internal const float TailSweepSeconds = 0.45f;

    internal const float TailRecoverSeconds = 0.12f;

    internal const float TailHalfWidth = 11f;

    /// <summary>tip：红色蛇尾。两股只是尾身的明暗，不是第二根藤。</summary>
    private static readonly Color TailColor = new(0.86f, 0.09f, 0.08f, 1f);

    private static readonly Color TailShade = new(0.42f, 0.03f, 0.04f, 1f);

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
        node.AddChildSafely(new ColorRect
        {
            Name = "Bar",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = DanmakuVineShamblerGraspingVinesConstants.BodyColor,
            Size = data.VisualSize,
        });
        node.AddChildSafely(new ColorRect
        {
            Name = "Core",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = DanmakuVineShamblerGraspingVinesConstants.HighlightColor,
            Position = new Vector2(3f, 4f),
            Size = new Vector2(data.VisualSize.X - 6f, data.VisualSize.Y - 8f),
        });
        return node;
    }

    internal static DanmakuBullet CreateTail(
        Vector2 pivot,
        float startDegrees,
        float sweepDegrees,
        float length,
        int damage)
    {
        var bullet = new DanmakuBullet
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
            },
        };
        return bullet;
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
            runtime.Angle = runtime.StartDegrees;
            runtime.Hot = false;
        }
        else if (runtime.Elapsed < windup + sweep)
        {
            if (!runtime.Hot)
                DanmakuCombatSounds.PlayWideSlashLow(0.86f);

            var along = Mathf.Clamp((runtime.Elapsed - windup) / sweep, 0f, 1f);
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

        var tip = Tip(runtime);
        var min = new Vector2(Mathf.Min(runtime.Pivot.X, tip.X), Mathf.Min(runtime.Pivot.Y, tip.Y));
        var max = new Vector2(Mathf.Max(runtime.Pivot.X, tip.X), Mathf.Max(runtime.Pivot.Y, tip.Y));
        bullet.Position = min;
        var extent = max - min;
        bullet.HitboxSize = new Vector2(Mathf.Max(extent.X, 8f), Mathf.Max(extent.Y, 8f));
        bullet.VisualSize = bullet.HitboxSize;
        return false;
    }

    internal static bool TouchesSoul(DanmakuBullet bullet, Rect2 soulHitbox)
    {
        if (bullet.SlitheringStranglerRuntime is not { Hot: true } runtime)
            return false;

        return SegmentHits(runtime.Pivot, Tip(runtime), soulHitbox, TailHalfWidth);
    }

    internal static bool TouchesGraze(DanmakuBullet bullet, Rect2 mask)
    {
        if (bullet.SlitheringStranglerRuntime is not { } runtime)
            return false;

        return SegmentHits(runtime.Pivot, Tip(runtime), mask, TailHalfWidth + 6f);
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
            runtime.Visual = visual;

        SyncTail(data);
        return node;
    }

    internal static void SyncTail(DanmakuBullet data)
    {
        if (data.SlitheringStranglerRuntime is not { } runtime || runtime.Visual == null)
            return;

        FillStrand(runtime, runtime.Visual.StrandA, 1f);
        FillStrand(runtime, runtime.Visual.StrandB, -1f);
        var alpha = runtime.Hot ? 1f : 0.72f;
        var tint = new Color(1f, 1f, 1f, alpha);
        runtime.Visual.StrandA.Modulate = tint;
        runtime.Visual.StrandB.Modulate = tint;
    }

    /// <summary>离锚点最近的框角，扫框内侧的 90°。</summary>
    internal static void PlanCornerSweep(Rect2 bounds, Vector2? anchor, out Vector2 pivot, out float startDegrees, out float sweepDegrees, out float length)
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
        length = Mathf.Min(bounds.Size.X, bounds.Size.Y) * 0.95f;
    }

    private static Vector2 Tip(DanmakuSlitheringStranglerRuntime runtime) =>
        runtime.Pivot + Vector2.Right.Rotated(Mathf.DegToRad(runtime.Angle)) * runtime.Length;

    private static void FillStrand(DanmakuSlitheringStranglerRuntime runtime, Line2D line, float sign)
    {
        const int samples = 8;
        var dir = Vector2.Right.Rotated(Mathf.DegToRad(runtime.Angle));
        var normal = new Vector2(-dir.Y, dir.X);
        var points = new Vector2[samples];
        var last = samples - 1;
        for (var i = 0; i < samples; i++)
        {
            var t = i / (float)last;
            var wave = Mathf.Sin(t * 2f * Mathf.Tau + runtime.Elapsed * 7f) * 3.5f * sign;
            points[i] = runtime.Pivot + dir * (runtime.Length * t) + normal * wave;
        }

        line.Points = points;
    }

    /// <summary>尾巴尖端在弹场里的位置。伙伴勾在这一端上。</summary>
    internal static bool TryGetTip(DanmakuBullet bullet, out Vector2 tip)
    {
        if (bullet.SlitheringStranglerRuntime is not { } runtime)
        {
            tip = default;
            return false;
        }

        tip = Tip(runtime);
        return true;
    }

    private static bool SegmentHits(Vector2 a, Vector2 b, Rect2 rect, float padding)
    {
        var box = new Rect2(
            rect.Position - new Vector2(padding, padding),
            rect.Size + new Vector2(padding * 2f, padding * 2f));
        const int samples = 10;
        for (var i = 0; i <= samples; i++)
        {
            if (box.HasPoint(a.Lerp(b, i / (float)samples)))
                return true;
        }

        return false;
    }

    internal sealed class TailVisual
    {
        internal Line2D StrandA { get; }

        internal Line2D StrandB { get; }

        internal TailVisual(Control root)
        {
            StrandA = MakeStrand("StrandA");
            StrandB = MakeStrand("StrandB");
            root.AddChildSafely(StrandA);
            root.AddChildSafely(StrandB);
        }

        internal void Dispose()
        {
            if (GodotObject.IsInstanceValid(StrandA))
                StrandA.QueueFree();

            if (GodotObject.IsInstanceValid(StrandB))
                StrandB.QueueFree();
        }

        private static Line2D MakeStrand(string name) =>
            new()
            {
                Name = name,
                Width = DanmakuVineShamblerGraspingVinesConstants.BodyWidthPx,
                DefaultColor = name == "StrandB" ? TailShade : TailColor,
                JointMode = Line2D.LineJointMode.Round,
                BeginCapMode = Line2D.LineCapMode.Round,
                EndCapMode = Line2D.LineCapMode.Round,
                Antialiased = true,
                ZIndex = 2,
            };
    }
}

internal sealed class DanmakuSlitheringStranglerRuntime
{
    internal Vector2 Pivot { get; init; }

    internal float StartDegrees { get; init; }

    internal float SweepDegrees { get; init; }

    internal float Length { get; init; }

    internal float Angle { get; set; }

    internal float Elapsed { get; set; }

    internal bool Hot { get; set; }

    internal DanmakuSlitheringStranglerBullets.TailVisual? Visual { get; set; }
}
