using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// 蛇行扼杀者甩动的蛇尾：根钉在战斗框上边框中点，像大摆锤一样往下垂着来回甩。
/// 颜色走 <see cref="DanmakuSnakeSkin"/>。重击的活塞藤见 <see cref="DanmakuSlitheringStranglerPiston"/>。
/// <para>
/// 摆角按真单摆算（θ = 0 是正下方）：θ'' = −(g/L)·sinθ − c·θ' + 加力。
/// 加力只在摆的方向上推，把摆的能量往这一趟的目标幅度上拉，所以每一趟幅度不一样，但始终是自然的单摆轨迹。
/// </para>
/// </summary>
internal static class DanmakuSlitheringStranglerBullets
{
    internal const string TailTypeId = "strangler_tail";

    /// <summary>尾巴从上边框垂下来的时间。伙伴在这一段里掉到尾钩上。</summary>
    internal const float LowerSeconds = 0.8f;

    /// <summary>甩的总时间。最后一段收力，摆幅自然变小。</summary>
    internal const float SwingSeconds = 5.4f;

    /// <summary>甩完收回上边框的时间。</summary>
    internal const float RaiseSeconds = 0.5f;

    /// <summary>摆长占框内高的比例。下方留一条带子给灵魂躲。</summary>
    private const float LengthOfBoxHeight = 0.5f;

    /// <summary>
    /// 重力。摆长约 168px 时小幅周期约 3 秒（一来一回），像游乐园的大摆锤那样沉。
    /// </summary>
    private const float Gravity = 740f;

    private const float Damping = 0.12f;

    /// <summary>加力的强度（rad/s²，按能量差的比例）。太大会一趟就冲到目标，看着像被拽。</summary>
    private const float PumpStrength = 5.5f;

    /// <summary>每一趟随机一个目标幅度。最大幅度时尾尖最快约 450px/s。</summary>
    private const float MinAmplitudeDeg = 50f;

    private const float MaxAmplitudeDeg = 78f;

    /// <summary>最后这么久收力，幅度降到这个角度附近。</summary>
    private const float CalmSeconds = 1.1f;

    private const float CalmAmplitudeDeg = 18f;

    /// <summary>刚垂好时给的第一推（rad/s），往随机一边。</summary>
    private const float KickRadPerSec = 1.3f;

    /// <summary>尾尖比根慢半拍，甩起来尾巴是弯的。</summary>
    private const float TipFollowRate = 6f;

    /// <summary>判定半宽。只有靠尾钩那一截伤人，上面那段是绳。</summary>
    internal const float TailHalfWidth = 8f;

    /// <summary>从这里往下（按长度比例）才伤人。</summary>
    private const float HotFromT = 0.62f;

    internal const int SpineCount = 24;

    private static Curve? _tailTaper;

    internal static float TotalSeconds => LowerSeconds + SwingSeconds + RaiseSeconds;

    /// <summary>上边框中点，尾巴从这里垂下来。</summary>
    internal static Vector2 PivotFor(Rect2 bounds) =>
        new(bounds.GetCenter().X, bounds.Position.Y - DanmakuArena.FrameBorderWidth * 0.5f);

    internal static DanmakuBullet CreateTail(Rect2 bounds, int damage)
    {
        var pivot = PivotFor(bounds);
        var length = bounds.Size.Y * LengthOfBoxHeight;
        var runtime = new DanmakuSlitheringStranglerRuntime
        {
            Pivot = pivot,
            Length = length,
            KickSign = Random.Shared.Next(2) == 0 ? -1f : 1f,
            TargetAmplitude = Mathf.DegToRad(Mathf.Lerp(MinAmplitudeDeg, MaxAmplitudeDeg, (float)Random.Shared.NextDouble())),
        };
        return new DanmakuBullet
        {
            TypeId = TailTypeId,
            Position = pivot,
            Velocity = Vector2.Zero,
            VisualSize = new Vector2(TailHalfWidth * 2f, length),
            HitboxSize = new Vector2(TailHalfWidth * 2f, length),
            TexturePath = string.Empty,
            GrazePoints = 3f,
            Indestructible = true,
            Damage = damage,
            SlitheringStranglerRuntime = runtime,
        };
    }

    internal static bool CanDamage(DanmakuBullet bullet) =>
        bullet.SlitheringStranglerRuntime is { Hot: true } && bullet.Damage > 0;

    internal static bool IsSwinging(DanmakuBullet bullet) =>
        bullet.SlitheringStranglerRuntime is { } r && r.Elapsed >= LowerSeconds && r.Elapsed < LowerSeconds + SwingSeconds;

    internal static bool IsRaising(DanmakuBullet bullet) =>
        bullet.SlitheringStranglerRuntime is { } r && r.Elapsed >= LowerSeconds + SwingSeconds;

    /// <summary>挂在尾钩上的那只伙伴的判定，由 pattern 每帧填。空就是没有伙伴。</summary>
    internal static void SetRider(DanmakuBullet bullet, Rect2? rider)
    {
        if (bullet.SlitheringStranglerRuntime is { } r)
            r.Rider = rider;
    }

    /// <summary>返回 true 表示整段结束，可以移除。</summary>
    internal static bool Tick(DanmakuBullet bullet, float delta)
    {
        var r = bullet.SlitheringStranglerRuntime;
        if (r == null)
            return true;

        r.Elapsed += delta;
        var t = r.Elapsed;
        if (t < LowerSeconds)
        {
            var u = Mathf.Clamp(t / LowerSeconds, 0f, 1f);
            r.Reach = 1f - Mathf.Pow(1f - u, 3f);
            r.Theta = Mathf.Sin(t * 5f) * 0.04f;
            r.Omega = 0f;
            r.Hot = false;
        }
        else if (t < LowerSeconds + SwingSeconds)
        {
            if (!r.Kicked)
            {
                r.Kicked = true;
                r.Omega = r.KickSign * KickRadPerSec;
                DanmakuCombatSounds.PlayWideSlashLow(0.58f);
            }

            r.Reach = 1f;
            var calm = t > LowerSeconds + SwingSeconds - CalmSeconds;
            StepPendulum(r, delta, calm);
            r.Hot = true;
        }
        else if (t < TotalSeconds)
        {
            var u = Mathf.Clamp((t - LowerSeconds - SwingSeconds) / RaiseSeconds, 0f, 1f);
            r.Reach = 1f - u * u;
            StepPendulum(r, delta, calm: true);
            r.Hot = false;
        }
        else
        {
            r.Visual?.Dispose();
            return true;
        }

        var follow = 1f - Mathf.Exp(-TipFollowRate * delta);
        r.TipTheta = Mathf.Lerp(r.TipTheta, r.Theta, follow);
        BuildSpine(r);
        FitBounds(bullet, r);
        return false;
    }

    private static void StepPendulum(DanmakuSlitheringStranglerRuntime r, float delta, bool calm)
    {
        var length = Mathf.Max(1f, r.Length);
        var target = calm ? Mathf.DegToRad(CalmAmplitudeDeg) : r.TargetAmplitude;
        var energy = 0.5f * r.Omega * r.Omega * length + Gravity * (1f - Mathf.Cos(r.Theta));
        var targetEnergy = Gravity * (1f - Mathf.Cos(target));
        var dir = Mathf.Abs(r.Omega) > 0.02f ? Mathf.Sign(r.Omega) : 0f;
        var pump = PumpStrength * Mathf.Clamp((targetEnergy - energy) / Mathf.Max(1f, targetEnergy), -1f, 1f) * dir;
        if (calm && pump > 0f)
            pump = 0f;

        // 小步积分，摆到最快那段也不会穿模或炸开。
        const int steps = 4;
        var h = delta / steps;
        for (var i = 0; i < steps; i++)
        {
            var alpha = -(Gravity / length) * Mathf.Sin(r.Theta) - Damping * r.Omega + pump;
            r.Omega += alpha * h;
            r.Theta += r.Omega * h;
        }

        var sign = Mathf.Sign(r.Omega);
        if (sign != 0f && sign != r.LastOmegaSign)
        {
            if (r.LastOmegaSign != 0f)
            {
                r.TargetAmplitude = Mathf.DegToRad(
                    Mathf.Lerp(MinAmplitudeDeg, MaxAmplitudeDeg, (float)Random.Shared.NextDouble()));
            }

            r.LastOmegaSign = sign;
        }
    }

    internal static bool TouchesSoul(DanmakuBullet bullet, Rect2 soulHitbox)
    {
        if (bullet.SlitheringStranglerRuntime is not { Hot: true } r)
            return false;

        if (r.Rider is { } rider && rider.Intersects(soulHitbox, includeBorders: true))
            return true;

        return SpineHits(r, soulHitbox, TailHalfWidth, HotFromT);
    }

    internal static bool TouchesGraze(DanmakuBullet bullet, Rect2 mask)
    {
        if (bullet.SlitheringStranglerRuntime is not { Hot: true } r)
            return false;

        if (r.Rider is { } rider && rider.Grow(7f).Intersects(mask, includeBorders: true))
            return true;

        return SpineHits(r, mask, TailHalfWidth + 7f, HotFromT);
    }

    /// <summary>勾伙伴的那一点：尾钩末端。</summary>
    internal static bool TryGetTip(DanmakuBullet bullet, out Vector2 tip)
    {
        if (bullet.SlitheringStranglerRuntime is not { } r)
        {
            tip = default;
            return false;
        }

        if (r.SpineCount < 2)
            BuildSpine(r);

        tip = r.Spine[r.SpineCount - 1];
        return true;
    }

    internal static Control CreateTailVisual(DanmakuBullet data)
    {
        var node = new Control
        {
            Name = $"Bullet_{TailTypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var visual = new TailVisual(node);
        if (data.SlitheringStranglerRuntime is { } r)
        {
            r.Visual = visual;
            BuildSpine(r);
        }

        SyncTail(data);
        return node;
    }

    internal static void SyncTail(DanmakuBullet data)
    {
        if (data.SlitheringStranglerRuntime is not { Visual: { } visual } r)
            return;

        if (r.SpineCount < 2)
            BuildSpine(r);

        var count = r.SpineCount;
        CopyPoints(visual.Shadow, r.Spine, count, new Vector2(1.5f, 2f));
        CopyPoints(visual.Body, r.Spine, count, Vector2.Zero);
        FillBelly(visual.Belly, r);
        visual.RootNub.Position = r.Pivot;

        var fade = TailFade(r);
        var tint = new Color(1f, 1f, 1f, fade);
        visual.Shadow.Modulate = tint;
        visual.Body.Modulate = tint;
        visual.Belly.Modulate = tint;
        visual.RootNub.Modulate = tint;
    }

    /// <summary>
    /// 从根往尾钩排点。角度沿长度从根的摆角过渡到慢半拍的尾尖摆角；最后一截往里卷成钩。
    /// 摆角 θ = 0 朝正下方，画面方向是 (sinθ, cosθ)。
    /// </summary>
    private static void BuildSpine(DanmakuSlitheringStranglerRuntime r)
    {
        var count = r.Spine.Length;
        var last = count - 1;
        var length = r.Length * Mathf.Max(0.02f, r.Reach);
        const float hookStart = 0.84f;
        var hookSign = r.KickSign;
        var point = r.Pivot;
        r.Spine[0] = point;
        var step = length / last;
        for (var i = 1; i < count; i++)
        {
            var t = i / (float)last;
            var theta = Mathf.Lerp(r.Theta, r.TipTheta, t * t);
            if (t > hookStart)
            {
                var u = (t - hookStart) / (1f - hookStart);
                theta += hookSign * Mathf.DegToRad(150f) * u * u;
            }

            point += new Vector2(Mathf.Sin(theta), Mathf.Cos(theta)) * step;
            r.Spine[i] = point;
        }

        r.SpineCount = count;
    }

    private static void FitBounds(DanmakuBullet bullet, DanmakuSlitheringStranglerRuntime r)
    {
        var min = r.Spine[0];
        var max = r.Spine[0];
        for (var i = 1; i < r.SpineCount; i++)
        {
            var p = r.Spine[i];
            min = new Vector2(Mathf.Min(min.X, p.X), Mathf.Min(min.Y, p.Y));
            max = new Vector2(Mathf.Max(max.X, p.X), Mathf.Max(max.Y, p.Y));
        }

        bullet.Position = min;
        var extent = max - min;
        bullet.HitboxSize = new Vector2(Mathf.Max(extent.X, 8f), Mathf.Max(extent.Y, 8f));
        bullet.VisualSize = bullet.HitboxSize;
    }

    private static bool SpineHits(DanmakuSlitheringStranglerRuntime r, Rect2 rect, float padding, float fromT)
    {
        if (r.SpineCount < 2)
            BuildSpine(r);

        var first = Mathf.Clamp(Mathf.FloorToInt(fromT * (r.SpineCount - 1)), 0, r.SpineCount - 2);
        for (var i = first; i < r.SpineCount - 1; i++)
        {
            if (SegmentHits(r.Spine[i], r.Spine[i + 1], rect, padding))
                return true;
        }

        return false;
    }

    private static void FillBelly(Line2D line, DanmakuSlitheringStranglerRuntime r)
    {
        var count = r.SpineCount;
        if (count < 2)
        {
            line.Visible = false;
            return;
        }

        var points = new Vector2[count];
        var last = count - 1;
        for (var i = 0; i < count; i++)
        {
            var prev = r.Spine[Math.Max(0, i - 1)];
            var next = r.Spine[Math.Min(last, i + 1)];
            var tangent = next - prev;
            var length = tangent.Length();
            var normal = length > 0.001f ? new Vector2(-tangent.Y, tangent.X) / length : Vector2.Right;
            points[i] = r.Spine[i] + normal * (2.2f * -r.KickSign);
        }

        line.Visible = true;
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

    private static float TailFade(DanmakuSlitheringStranglerRuntime r)
    {
        var left = TotalSeconds - r.Elapsed;
        return left >= 0.12f ? 1f : Mathf.Clamp(left / 0.12f, 0f, 1f);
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

    private static Line2D MakeTailLine(string name, float width, Color color, bool textured, int z)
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
            WidthCurve = TailTaper(),
        };
        if (textured)
        {
            line.Texture = DanmakuSnakeSkin.BrightScales;
            line.TextureMode = Line2D.LineTextureMode.Tile;
            line.TextureFilter = CanvasItem.TextureFilterEnum.Linear;
            line.TextureRepeat = CanvasItem.TextureRepeatEnum.Enabled;
        }

        return line;
    }

    /// <summary>根细（绳），越往下越粗（摆锤那头有分量），尾钩再收尖。</summary>
    private static Curve TailTaper()
    {
        if (_tailTaper != null && GodotObject.IsInstanceValid(_tailTaper))
            return _tailTaper;

        var curve = new Curve();
        curve.AddPoint(new Vector2(0f, 0.5f));
        curve.AddPoint(new Vector2(0.55f, 0.7f));
        curve.AddPoint(new Vector2(0.8f, 1f));
        curve.AddPoint(new Vector2(1f, 0.45f));
        _tailTaper = curve;
        return curve;
    }

    private static Polygon2D MakeNub()
    {
        const int n = 14;
        const float radius = 8f;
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
        internal Line2D Shadow { get; }

        internal Line2D Body { get; }

        internal Line2D Belly { get; }

        internal Polygon2D RootNub { get; }

        internal TailVisual(Control root)
        {
            Shadow = MakeTailLine("Shadow", 22f, DanmakuSnakeSkin.TailOutline, textured: false, z: 1);
            Body = MakeTailLine("Body", 18f, DanmakuSnakeSkin.Body, textured: true, z: 3);
            Belly = MakeTailLine("Belly", 6f, DanmakuSnakeSkin.Belly, textured: true, z: 4);
            RootNub = MakeNub();
            root.AddChildSafely(Shadow);
            root.AddChildSafely(Body);
            root.AddChildSafely(Belly);
            root.AddChildSafely(RootNub);
        }

        internal void Dispose()
        {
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

    internal float Length { get; init; }

    /// <summary>第一推往哪边，也决定尾钩往哪边卷。</summary>
    internal float KickSign { get; init; } = 1f;

    /// <summary>摆角（弧度），0 是正下方，正值往画面右边摆。</summary>
    internal float Theta { get; set; }

    internal float Omega { get; set; }

    /// <summary>尾尖的摆角，慢半拍跟着根。</summary>
    internal float TipTheta { get; set; }

    /// <summary>这一趟要摆到的幅度（弧度）。每次换方向重抽。</summary>
    internal float TargetAmplitude { get; set; }

    internal float LastOmegaSign { get; set; }

    internal bool Kicked { get; set; }

    /// <summary>垂下 / 收回时露出来的长度比例。</summary>
    internal float Reach { get; set; }

    internal float Elapsed { get; set; }

    internal bool Hot { get; set; }

    internal Rect2? Rider { get; set; }

    internal Vector2[] Spine { get; } = new Vector2[DanmakuSlitheringStranglerBullets.SpineCount];

    internal int SpineCount { get; set; }

    internal DanmakuSlitheringStranglerBullets.TailVisual? Visual { get; set; }
}
