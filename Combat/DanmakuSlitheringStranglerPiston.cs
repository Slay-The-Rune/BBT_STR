using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// <c>id=45</c> 重击的活塞藤。根钉在框左或右边上，先像压紧的弹簧缩在边上发抖，
/// 预警满了一下弹出去横扫到对面，抖一下，再像弹簧一样带一点回弹收回边里。
/// 两股红蛇皮绕着中线拧，圈数不变：缩着时圈挤成一团，弹出去时拉成一条长麻花。
/// </summary>
internal static class DanmakuSlitheringStranglerPiston
{
    internal const string TypeId = "strangler_piston";

    /// <summary>预警到弹出。规格写 0.5 秒。</summary>
    internal const float CoilSeconds = 0.5f;

    internal const float FireSeconds = 0.08f;

    internal const float HoldSeconds = 0.16f;

    internal const float RetractSeconds = 0.4f;

    internal const float SinkSeconds = 0.18f;

    internal const float TotalSeconds = CoilSeconds + FireSeconds + HoldSeconds + RetractSeconds + SinkSeconds;

    /// <summary>判定半高。画出来的麻花更宽，外圈留给擦弹。</summary>
    internal const float HitHalfHeight = 9f;

    private const float GrazeRim = 7f;

    /// <summary>平时露在框边的弹簧长度。</summary>
    private const float RestLength = 30f;

    /// <summary>蓄力压到最紧时的长度。</summary>
    private const float CompressedLength = 15f;

    /// <summary>头停在对面墙前这么远，不穿出框。</summary>
    private const float FarWallGap = 8f;

    /// <summary>根稍微埋进框边，看起来是从边里伸出来的。</summary>
    private const float RootInset = 6f;

    /// <summary>收回到这么短以后就不伤人了。</summary>
    private const float HotMinLength = 42f;

    private const float CoilTurns = 6f;

    private const int Samples = 72;

    private static readonly Vector2 Offscreen = new(-100000f, -100000f);

    internal static DanmakuBullet Create(Rect2 bounds, bool fromLeft, float y, int damage)
    {
        var wallX = fromLeft ? bounds.Position.X : bounds.End.X;
        var dir = fromLeft ? 1f : -1f;
        var runtime = new DanmakuStranglerPistonRuntime
        {
            WallX = wallX,
            Dir = dir,
            Y = y,
            Reach = Mathf.Max(RestLength + 20f, bounds.Size.X - FarWallGap + RootInset),
            Extension = 0f,
        };

        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = Offscreen,
            Velocity = Vector2.Zero,
            VisualSize = Vector2.Zero,
            HitboxSize = Vector2.Zero,
            TexturePath = string.Empty,
            GrazePoints = 2f,
            Indestructible = true,
            Damage = damage,
            StranglerPistonRuntime = runtime,
        };
    }

    internal static bool IsHot(DanmakuBullet bullet) =>
        bullet.StranglerPistonRuntime is { Hot: true };

    internal static bool CanDamage(DanmakuBullet bullet) => IsHot(bullet) && bullet.Damage > 0;

    /// <summary>擦弹比判定上下各宽 <see cref="GrazeRim"/>，对上画出来的麻花外圈。</summary>
    internal static bool TouchesGraze(DanmakuBullet bullet, Rect2 mask) =>
        IsHot(bullet)
        && new Rect2(bullet.Position, bullet.HitboxSize)
            .GrowIndividual(0f, GrazeRim, 0f, GrazeRim)
            .Intersects(mask, includeBorders: true);

    /// <summary>返回 true 表示整段结束，可以移除。</summary>
    internal static bool Tick(DanmakuBullet bullet, float delta)
    {
        var r = bullet.StranglerPistonRuntime;
        if (r == null)
            return true;

        r.Elapsed += delta;
        var t = r.Elapsed;
        float ext;
        var shake = 0f;
        if (t < CoilSeconds)
        {
            var u = t / CoilSeconds;
            var grow = Mathf.Clamp(t / 0.12f, 0f, 1f);
            ext = Mathf.Lerp(0f, RestLength, EaseOutCubic(grow));
            ext = Mathf.Lerp(ext, CompressedLength, u * u * grow);
            shake = Mathf.Sin(t * 70f) * 1.6f * u;
        }
        else if ((t -= CoilSeconds) < FireSeconds)
        {
            if (!r.Fired)
            {
                r.Fired = true;
                DanmakuCombatSounds.PlayWideSlashLow(0.78f);
            }

            var v = t / FireSeconds;
            ext = Mathf.Lerp(CompressedLength, r.Reach, 1f - Mathf.Pow(1f - v, 4f));
        }
        else if ((t -= FireSeconds) < HoldSeconds)
        {
            var h = t / HoldSeconds;
            ext = r.Reach - Mathf.Abs(Mathf.Sin(h * Mathf.Tau * 2.5f)) * 7f * (1f - h);
        }
        else if ((t -= HoldSeconds) < RetractSeconds)
        {
            ext = Mathf.Lerp(r.Reach, RestLength, EaseOutBack(t / RetractSeconds, 1.6f));
        }
        else if ((t -= RetractSeconds) < SinkSeconds)
        {
            ext = Mathf.Lerp(RestLength, 0f, EaseInCubic(t / SinkSeconds));
        }
        else
        {
            r.Hot = false;
            return true;
        }

        r.Extension = Mathf.Max(0f, ext);
        r.Shake = shake;
        r.Hot = r.Fired && r.Elapsed < CoilSeconds + FireSeconds + HoldSeconds + RetractSeconds
            && r.Extension >= HotMinLength;
        FitHitbox(bullet, r);
        return false;
    }

    private static void FitHitbox(DanmakuBullet bullet, DanmakuStranglerPistonRuntime r)
    {
        if (!r.Hot)
        {
            bullet.Position = Offscreen;
            bullet.HitboxSize = Vector2.Zero;
            return;
        }

        var head = Head(r);
        var x0 = Mathf.Min(r.WallX, head.X);
        var x1 = Mathf.Max(r.WallX, head.X);
        bullet.Position = new Vector2(x0, r.Y - HitHalfHeight);
        bullet.HitboxSize = new Vector2(Mathf.Max(1f, x1 - x0), HitHalfHeight * 2f);
    }

    private static Vector2 Root(DanmakuStranglerPistonRuntime r) =>
        new(r.WallX - r.Dir * RootInset, r.Y);

    private static Vector2 Head(DanmakuStranglerPistonRuntime r) =>
        new(r.WallX - r.Dir * RootInset + r.Dir * r.Extension, r.Y + r.Shake);

    internal static Control CreateVisual(DanmakuBullet data)
    {
        var node = new Control
        {
            Name = $"Bullet_{TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = Vector2.Zero,
        };

        if (data.StranglerPistonRuntime is { } r)
            r.Visual = new PistonVisual(node);

        SyncVisual(data);
        return node;
    }

    internal static void SyncVisual(DanmakuBullet data)
    {
        if (data.StranglerPistonRuntime is not { Visual: { } v } r)
            return;

        var root = Root(r);
        var head = Head(r);
        var ext = r.Extension;

        var warnAlpha = r.Elapsed < CoilSeconds
            ? 0.35f + 0.5f * (0.5f + 0.5f * Mathf.Sin(r.Elapsed * 30f))
            : Mathf.Clamp(1f - (r.Elapsed - CoilSeconds) / 0.1f, 0f, 1f) * 0.6f;
        v.Warning.Visible = warnAlpha > 0.02f;
        v.Warning.Points = [root, new Vector2(root.X + r.Dir * r.Reach, r.Y)];
        v.Warning.Modulate = new Color(1f, 1f, 1f, warnAlpha);

        var fade = r.Elapsed > TotalSeconds - SinkSeconds
            ? Mathf.Clamp((TotalSeconds - r.Elapsed) / SinkSeconds, 0f, 1f)
            : 1f;
        var tint = new Color(1f, 1f, 1f, fade);
        var visible = ext > 1f;

        // 圈数固定：短的时候挤成弹簧，长的时候拉开成麻花；拉开后股也收窄一点。
        var squeeze = Mathf.Clamp(1f - (ext - CompressedLength) / 150f, 0f, 1f);
        var amplitude = Mathf.Lerp(4.5f, 10f, squeeze);
        var spin = r.Fired ? r.Elapsed * 9f : 0f;
        FillStrand(v.StrandA, root, head, amplitude, spin, 1f, visible);
        FillStrand(v.StrandB, root, head, amplitude, spin, -1f, visible);
        v.Core.Visible = visible;
        v.Core.Points = [root, head];
        v.StrandA.Modulate = tint;
        v.StrandB.Modulate = tint;
        v.Core.Modulate = new Color(1f, 1f, 1f, fade * 0.7f);

        v.Socket.Position = root;
        v.Socket.Modulate = tint;
        v.Head.Visible = visible;
        v.Head.Position = head;
        v.Head.Scale = new Vector2(r.Dir, 1f);
        v.Head.Modulate = tint;
    }

    private static void FillStrand(Line2D line, Vector2 root, Vector2 head, float amplitude, float spin, float sign, bool visible)
    {
        line.Visible = visible;
        if (!visible)
            return;

        var points = new Vector2[Samples];
        var last = Samples - 1;
        for (var i = 0; i < Samples; i++)
        {
            var s = i / (float)last;
            var taper = Mathf.Min(1f, s / 0.08f) * Mathf.Min(1f, (1f - s) / 0.12f + 0.25f);
            var wave = Mathf.Sin(s * CoilTurns * Mathf.Tau + spin) * amplitude * sign * taper;
            points[i] = root.Lerp(head, s) + new Vector2(0f, wave);
        }

        line.Points = points;
    }

    private static float EaseOutCubic(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        return 1f - Mathf.Pow(1f - t, 3f);
    }

    private static float EaseInCubic(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        return t * t * t;
    }

    private static float EaseOutBack(float t, float c1)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        var c3 = c1 + 1f;
        var u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }

    private static Line2D MakeStrand(string name, float width, Color color, int z)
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
            Texture = DanmakuSnakeSkin.BrightScales,
            TextureMode = Line2D.LineTextureMode.Tile,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            TextureRepeat = CanvasItem.TextureRepeatEnum.Enabled,
        };
        return line;
    }

    internal sealed class PistonVisual
    {
        internal Line2D Warning { get; }

        internal Line2D Core { get; }

        internal Line2D StrandA { get; }

        internal Line2D StrandB { get; }

        internal Polygon2D Socket { get; }

        internal Polygon2D Head { get; }

        internal PistonVisual(Control root)
        {
            Warning = new Line2D
            {
                Name = "Warning",
                Width = 2.4f,
                DefaultColor = DanmakuSnakeSkin.Telegraph,
                Antialiased = true,
                ZIndex = 0,
            };
            Core = new Line2D
            {
                Name = "Core",
                Width = 5f,
                DefaultColor = DanmakuSnakeSkin.Mate,
                BeginCapMode = Line2D.LineCapMode.Round,
                EndCapMode = Line2D.LineCapMode.Round,
                Antialiased = true,
                ZIndex = 1,
            };
            StrandA = MakeStrand("StrandA", 7.5f, DanmakuSnakeSkin.Body, 3);
            StrandB = MakeStrand("StrandB", 7f, DanmakuSnakeSkin.Mate.Lerp(DanmakuSnakeSkin.Body, 0.45f), 2);
            Socket = MakeSocket();
            Head = MakeHead();
            root.AddChildSafely(Warning);
            root.AddChildSafely(Core);
            root.AddChildSafely(StrandB);
            root.AddChildSafely(StrandA);
            root.AddChildSafely(Head);
            root.AddChildSafely(Socket);
        }

        private static Polygon2D MakeSocket()
        {
            const int n = 16;
            var points = new Vector2[n];
            for (var i = 0; i < n; i++)
            {
                var a = i / (float)n * Mathf.Tau;
                points[i] = new Vector2(Mathf.Cos(a) * 7f, Mathf.Sin(a) * 12f);
            }

            return new Polygon2D
            {
                Name = "Socket",
                Color = DanmakuSnakeSkin.Mate,
                Polygon = points,
                ZIndex = 4,
            };
        }

        /// <summary>尾尖：朝前的一枚尖鳞，局部朝 +X，方向靠 Scale.X 翻。</summary>
        private static Polygon2D MakeHead() =>
            new()
            {
                Name = "Head",
                Color = DanmakuSnakeSkin.Belly,
                Polygon =
                [
                    new Vector2(-6f, -9f),
                    new Vector2(4f, -6f),
                    new Vector2(13f, 0f),
                    new Vector2(4f, 6f),
                    new Vector2(-6f, 9f),
                    new Vector2(-2f, 0f),
                ],
                ZIndex = 4,
            };
    }
}

internal sealed class DanmakuStranglerPistonRuntime
{
    internal float WallX { get; init; }

    /// <summary>+1 从左墙往右伸，-1 从右墙往左伸。</summary>
    internal float Dir { get; init; }

    internal float Y { get; init; }

    /// <summary>根到头的最长距离。</summary>
    internal float Reach { get; init; }

    internal float Extension { get; set; }

    internal float Shake { get; set; }

    internal float Elapsed { get; set; }

    internal bool Fired { get; set; }

    internal bool Hot { get; set; }

    internal DanmakuSlitheringStranglerPiston.PistonVisual? Visual { get; set; }
}
