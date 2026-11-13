using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat;

/// <summary>
/// 仪式兽的四芒星运动模板。贴图和青色加色跟 <see cref="DanmakuCeremonialBeastDeathStarBullet"/> 同一张，不走它的吸引追踪。
/// <list type="bullet">
/// <item><c>ClockwiseLine</c> / <c>CounterClockwiseLine</c>：1 号时钟式。四颗首尾相接、没有空隙，
/// 像时针一样绕最里面那颗转。<c>OrbitRadius</c> 是到枢轴的距离，枢轴那颗是 0。</item>
/// <item><c>Orbit</c>：2 号公转式。三颗在等边三角形的顶点上，绕三角形中心转。</item>
/// <item><c>Conveyor</c>：3 号传送带式。竖直上升或下降，中间留空，离开框的一侧就从对面绕回来。</item>
/// <item><c>Fixed</c>：不动，只自转。id=62 d=1 的内框边。</item>
/// <item><c>Border</c>：id=62 d=0，沿当前上下框边跟滚屏循环，接触伤害。</item>
/// </list>
/// FIRST=8，不可擦、不可消。显示高度不超过 <see cref="MaxDisplayHeightPx"/>。
/// <c>OrbitOmega</c> 正值逆时针、负值顺时针。
/// </summary>
internal enum DanmakuCeremonialBeastCryStarKind
{
    ClockwiseLine = 1,
    CounterClockwiseLine = 2,
    Orbit = 3,
    Conveyor = 4,
    Fixed = 5,
    Border = 6,
}

internal sealed class DanmakuCeremonialBeastCryStarRuntime
{
    internal required DanmakuCeremonialBeastCryStarKind Kind { get; init; }

    /// <summary>为真时 X 跟 <see cref="DanmakuOrangeSoulGameplay.FakeCamXDr"/> 滚。封闭框（自由飞行）里为假。</summary>
    internal required bool FollowsWorld { get; init; }

    /// <summary>出生时的中心 X（框内坐标）。传送带和摆动都不改这个锚。</summary>
    internal required float AnchorX { get; init; }

    /// <summary>摆动和公转的中心 Y。传送带改走 <see cref="LoopOffset"/>。</summary>
    internal required float BaseY { get; init; }

    internal float EntryCamXDr { get; init; }

    internal float BeltOffset { get; set; }

    /// <summary>传送带速度（屏幕 px/秒）。正值让 Y 增大，也就是向下。再乘世界放慢。</summary>
    internal float BeltSpeedPxPerSec { get; init; }

    /// <summary>带符号。上星为负、下星为正时，同一相位会对称分开（Y 朝下）。</summary>
    internal float BobAmp { get; init; }

    internal float BobOmega { get; init; }

    internal float BobPhase { get; init; }

    internal float Spin { get; set; }

    internal float SpinRate { get; init; }

    internal float Elapsed { get; set; }

    /// <summary>
    /// Clock hand: distance from the pivot star. Zero keeps that star on the pivot.
    /// Orbit: radius of one group. Both use the same integrator.
    /// </summary>
    internal float OrbitRadius { get; init; }

    /// <summary>
    /// Signed angular rate before speed scales. Positive is counter-clockwise, negative is clockwise.
    /// Path scale does not flip the sign.
    /// </summary>
    internal float OrbitOmega { get; init; }

    internal float OrbitPhase { get; init; }

    /// <summary>传送带绕回的长度。0 表示不绕。</summary>
    internal float LoopPeriod { get; init; }

    /// <summary>传送带出生 Y，加上 <see cref="BeltOffset"/> 之后按周期取余。</summary>
    internal float LoopOffset { get; init; }

    /// <summary>
    /// Extra multiplier on the clock hand's angle, the orbit's angle, and conveyor travel, on top of
    /// <see cref="DanmakuCeremonialBeastCryStarBullet.MidBandYSpeedScale"/>.
    /// The four stars of a clock hand share one angular rate, so the hand stays rigid.
    /// The orbit uses 0.85 times the radius compensation, so along-track speed does not rise with the circle.
    /// Conveyors use 1.25 and do not take the 0.85. Self-spin and FakeCam do not read this.
    /// </summary>
    internal float PathSpeedScale { get; init; } = 1f;

    internal bool PoseReady { get; set; }

    internal float SmoothedSpin { get; set; }

    internal float SmoothedBobPhase { get; set; }

    internal float SmoothedOrbitPhase { get; set; }

    internal float SmoothedBelt { get; set; }

    internal bool BorderBottom { get; init; }

    internal float BorderInset { get; init; }

    internal float BorderXFraction { get; init; }
}

internal static class DanmakuCeremonialBeastCryStarBullet
{
    internal const string TypeId = "ceremonial_beast_cry_star";

    /// <summary>不可擦。擦弹环不给 TP，也不算擦到这颗星。</summary>
    internal const float GrazePoints = 0f;

    internal const float HitboxScale = 0.75f;

    /// <summary>60 DR。边框星的显示直径也不许超过这个，也就是 3 倍魂高。</summary>
    internal const float MaxDisplayHeightPx = 120f;

    /// <summary>
    /// Mid-band stations ①–⑤ only: death-star 26 DR × pixel scale × <see cref="MidBandSizeScale"/> (78px).
    /// Initial size before this scale is 52px. Still under <see cref="MaxDisplayHeightPx"/>, so sprite and hitbox are both 1.5×.
    /// Border stars read <see cref="MaxDisplayHeightPx"/> and are not scaled.
    /// </summary>
    internal const float MidBandSizeScale = 1.5f;

    /// <summary>
    /// Playtest after PR#31: bullet motion feels about 30% slower than the installed 3× Y rate.
    /// Multiplies self-spin. Folded into <see cref="MidBandYSpeedScale"/> for the spinning lines, the orbit, and the conveyors.
    /// FakeCam X follow, deer contact, and rewind stay at 1× relative to this factor.
    /// <see cref="MidBandPaceScale"/> is a later nudge and is not folded in here, so it does not slow self-spin or conveyor vertical.
    /// </summary>
    internal const float BulletMotionScale = 0.7f;

    /// <summary>
    /// Vertical displacement rate locked by PR#31 (3×) times <see cref="BulletMotionScale"/> (0.7).
    /// This is the pre-Oct-28 baseline. The spinning lines and the orbit multiply <see cref="NonConveyorMotionScale"/>
    /// on the shared angle. The orbit also divides by its radius growth. Conveyors multiply
    /// <see cref="ConveyorSpeedScale"/> instead, and do not take the 0.85.
    /// FakeCam X follow is not this scale.
    /// </summary>
    internal const float MidBandYSpeedScale = 3f * BulletMotionScale;

    /// <summary>
    /// Spinning-line and orbit angular rate, on top of <see cref="MidBandYSpeedScale"/>.
    /// The line is not divided by arm length. The orbit is divided by <see cref="OrbitRadiusScale"/> in the pattern.
    /// </summary>
    internal const float NonConveyorMotionScale = 0.85f;

    /// <summary>
    /// Another −12% on mid-band pace, after the 0.85 nudge. 0.88, not a new motion system.
    /// The cry pattern multiplies the idle camera base by this, so the spinning lines, the orbits,
    /// conveyors ④⑤, and the deer share one slower horizontal scroll and the formation stays locked.
    /// Line and orbit path scale take it too, so their angular rate slows with that scroll and the
    /// vertical-crossing pose does not walk off. Conveyor vertical does not take it.
    /// Self-spin stays on <see cref="BulletMotionScale"/> only.
    /// Float32 at 0.88: camera base −14.08 DR/logic frame, idle scroll 844.8 px/s (was −16 and 960).
    /// Line angular rate 2.19912 rad/s. Nominal outer tip (arm 240.472) 528.827 px/s (was 600.940).
    /// Orbit angular rate after the 1.56 radius compensation is 1.40969 rad/s; along-track stays
    /// baseRadius × 2.19912. Conveyor vertical stays 262.5 px/s. Conveyor horizontal idle is 844.8 px/s.
    /// </summary>
    internal const float MidBandPaceScale = 0.88f;

    /// <summary>Conveyor ④⑤ vertical rate, on top of <see cref="MidBandYSpeedScale"/>. Not combined with the 0.85 or <see cref="MidBandPaceScale"/>.</summary>
    internal const float ConveyorSpeedScale = 1.25f;

    /// <summary>
    /// Orbit radius versus the clear-band radius. Station ③.
    /// 1.3 is the evening lock (+30%). The 2026-10-28 playtest multiplies that current radius by 1.2 again
    /// (about ×1.56 from the original clear-band radius). Do not replace 1.3 with 1.2.
    /// Cry's path scale divides angular rate by this growth so a larger circle is not a faster spin.
    /// </summary>
    internal const float OrbitRadiusScale = 1.3f * 1.2f;

    internal const float MidBandExtentPx =
        DanmakuCeremonialBeastDeathStarBullet.DisplayDr * DanmakuOrangeSoulAssets.PixelScale * MidBandSizeScale;

    /// <summary>画出的橙魂高度（40px）。</summary>
    internal static float DrawnSoulHeightPx =>
        DanmakuOrangeSoulAssets.HeartSourceSize * DanmakuOrangeSoulAssets.PixelScale;

    /// <summary>
    /// Center spacing on a conveyor. Was 3× soul height (120px), which left the 40px heart squeezed
    /// between 78px stars. 4.5× (180px) opens a lane wider than the heart.
    /// </summary>
    internal const float ConveyorGapSoulHeights = 4.5f;

    internal static float ConveyorGapPx => DrawnSoulHeightPx * ConveyorGapSoulHeights;

    /// <summary>
    /// How fast the drawn pose chases the integrated phase. Steady speed is unchanged; hitches ease instead of snapping.
    /// Cry's line phase leads by ω / this so the picture, not the integral, is vertical at the soul.
    /// </summary>
    internal const float PoseEaseRate = 16f;

    /// <summary>传送带速度（px/秒）。正值向下。</summary>
    internal const float ConveyorSpeedPx = 100f;

    internal static readonly Color CyanTint = DanmakuCeremonialBeastDeathStarBullet.CyanTint;

    internal static readonly Color GlowTint = DanmakuCeremonialBeastDeathStarBullet.GlowTint;

    internal const string TexturePath = DanmakuCeremonialBeastDeathStarBullet.TexturePath;

    private const float GlowSizeMul = 1.45f;

    private static CanvasItemMaterial? _additive;

    internal static DanmakuBullet Create(
        DanmakuCeremonialBeastCryStarKind kind,
        Vector2 center,
        float entryCamXDr,
        float spin,
        float spinRate,
        float bobAmp,
        float bobOmega,
        int damage,
        MonsterModel? damageSource,
        float orbitRadius = 0f,
        float orbitOmega = 0f,
        float orbitPhase = 0f,
        float beltSpeedPxPerSec = 0f,
        float loopPeriod = 0f,
        float loopOffset = 0f,
        float pathSpeedScale = 1f,
        float bobPhase = 0f,
        bool followsWorld = true,
        float extentPx = MidBandExtentPx,
        bool borderBottom = false,
        float borderInset = 0f,
        float borderXFraction = 0f)
    {
        var extent = Mathf.Clamp(extentPx, 8f, MaxDisplayHeightPx);
        var size = new Vector2(extent, extent);
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = center - size * 0.5f,
            Velocity = Vector2.Zero,
            VisualSize = size,
            HitboxSize = size * HitboxScale,
            TexturePath = TexturePath,
            GrazePoints = GrazePoints,
            Indestructible = true,
            Damage = damage,
            DamageSource = damageSource,
            OutOfBoundsFadeSeconds = null,
            RotationRadians = spin,
            CryStarRuntime = new DanmakuCeremonialBeastCryStarRuntime
            {
                Kind = kind,
                FollowsWorld = followsWorld,
                AnchorX = center.X,
                BaseY = center.Y,
                EntryCamXDr = entryCamXDr,
                BeltSpeedPxPerSec = beltSpeedPxPerSec,
                BobAmp = bobAmp,
                BobOmega = bobOmega,
                BobPhase = bobPhase,
                Spin = spin,
                SpinRate = spinRate,
                OrbitRadius = orbitRadius,
                OrbitOmega = orbitOmega,
                OrbitPhase = orbitPhase,
                LoopPeriod = loopPeriod,
                LoopOffset = loopOffset,
                PathSpeedScale = pathSpeedScale,
                BorderBottom = borderBottom,
                BorderInset = borderInset,
                BorderXFraction = borderXFraction,
            },
        };
    }

    private static bool SpinsAsLine(DanmakuCeremonialBeastCryStarKind kind) =>
        kind == DanmakuCeremonialBeastCryStarKind.ClockwiseLine
        || kind == DanmakuCeremonialBeastCryStarKind.CounterClockwiseLine;

    internal static void TickMotion(DanmakuBullet bullet, float delta, Rect2 bounds)
    {
        var rt = bullet.CryStarRuntime;
        if (rt == null)
            return;

        // 撞击顿帧时星跟心一起停。
        if (DanmakuOrangeSoulGameplay.IsFrozen && rt.PoseReady)
            return;

        var world = Mathf.Clamp(DanmakuOrangeSoulGameplay.WorldTimeScale, 0f, 1f);
        var dt = rt.FollowsWorld ? delta * world : delta;
        rt.Elapsed += dt;
        var path = rt.PathSpeedScale > 0f ? rt.PathSpeedScale : 1f;
        // Self-spin stays on BulletMotionScale only. The −15% path scale is not applied here.
        rt.Spin += rt.SpinRate * BulletMotionScale * dt;
        if (rt.BeltSpeedPxPerSec != 0f)
            rt.BeltOffset += rt.BeltSpeedPxPerSec * MidBandYSpeedScale * path * dt;

        var camDx = 0f;
        if (rt.FollowsWorld)
        {
            // WorldTimeScale is already baked into the camera step. Follow the same
            // interpolated X the rods use, still at 1×, so the strip does not hitch each logic tick.
            camDx = (DanmakuOrangeSoulGameplay.VisualFakeCamXDr - rt.EntryCamXDr)
                * DanmakuOrangeSoulAssets.PixelScale;
        }

        var snap = !rt.PoseReady;
        var spin = Damp(rt.SmoothedSpin, rt.Spin, dt, snap);
        rt.SmoothedSpin = spin;

        var x = rt.AnchorX + camDx;
        float y;
        if (rt.Kind == DanmakuCeremonialBeastCryStarKind.Border)
        {
            // 横向跟滚屏、回卷反向，绕回可见宽度；纵向始终贴当前上下边沿。
            var width = Mathf.Max(1f, bounds.Size.X);
            x = bounds.Position.X + Mod(rt.BorderXFraction * width + camDx, width);
            y = (rt.BorderBottom ? bounds.End.Y : bounds.Position.Y) + rt.BorderInset;
        }
        else if (rt.Kind == DanmakuCeremonialBeastCryStarKind.Conveyor && rt.LoopPeriod > 1f)
        {
            var belt = Damp(rt.SmoothedBelt, rt.BeltOffset, dt, snap);
            rt.SmoothedBelt = belt;
            y = Mod(rt.LoopOffset + belt, rt.LoopPeriod);
        }
        else if (rt.OrbitRadius > 0f
            && (SpinsAsLine(rt.Kind) || rt.Kind == DanmakuCeremonialBeastCryStarKind.Orbit))
        {
            // Along-track rate is PathSpeedScale. A line uses 0.85 × pace on one angle shared by all three stars.
            // An orbit uses that product compensated by the radius growth, so the larger circle is not faster.
            // Conveyors do not take the pace here; their horizontal slowdown is the paced camera in camDx.
            // FakeCam stays in camDx and is not part of this angle.
            // Screen Y grows downward. Positive omega moves from +X toward up, counter-clockwise.
            // Station ① stores a negative omega, which is clockwise. The two top orbit groups do too.
            // The bottom orbit group stores a positive omega. A radius of 0 is the pivot and stays put.
            var target = rt.Elapsed * rt.OrbitOmega * MidBandYSpeedScale * path + rt.OrbitPhase;
            var ang = Damp(rt.SmoothedOrbitPhase, target, dt, snap);
            rt.SmoothedOrbitPhase = ang;
            x += Mathf.Cos(ang) * rt.OrbitRadius;
            y = rt.BaseY - Mathf.Sin(ang) * rt.OrbitRadius;
        }
        else
        {
            y = rt.BaseY;
            if (rt.BobAmp != 0f)
            {
                var target = rt.Elapsed * rt.BobOmega * MidBandYSpeedScale * path + rt.BobPhase;
                var phase = Damp(rt.SmoothedBobPhase, target, dt, snap);
                rt.SmoothedBobPhase = phase;
                y += Mathf.Sin(phase) * rt.BobAmp;
            }
        }

        rt.PoseReady = true;
        var center = new Vector2(x, y);
        bullet.Position = center - bullet.VisualSize * 0.5f;
        bullet.RotationRadians = spin;
    }

    /// <summary>
    /// Exponential chase. A constant rate keeps a fixed lag and the same steady speed,
    /// so a hitch eases instead of popping the star to the next sample.
    /// </summary>
    private static float Damp(float current, float target, float dt, bool snap)
    {
        if (snap || dt <= 0f)
            return target;

        var t = 1f - Mathf.Exp(-PoseEaseRate * dt);
        return Mathf.Lerp(current, target, t);
    }

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        var visualCenter = bullet.Position + bullet.VisualSize * 0.5f;
        return new Rect2(visualCenter - bullet.HitboxSize * 0.5f, bullet.HitboxSize);
    }

    internal static Control CreateVisual(DanmakuBullet data)
    {
        // The Control stays at the field origin. Godot snaps Control origins to pixels, which
        // makes spin and orbit step. A Sprite2D child keeps the fractional center and angle.
        var node = new Control
        {
            Name = $"Bullet_{data.TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = Vector2.Zero,
            Size = Vector2.Zero,
            Position = Vector2.Zero,
            Rotation = 0f,
            PivotOffset = Vector2.Zero,
            ZIndex = 1,
            ClipContents = false,
        };

        var motion = new Node2D
        {
            Name = "Motion",
            ZIndex = 1,
            YSortEnabled = false,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        node.AddChildSafely(motion);
        if (ResourceLoader.Exists(TexturePath))
        {
            var texture = GD.Load<Texture2D>(TexturePath);
            if (texture != null)
            {
                motion.AddChildSafely(new Sprite2D
                {
                    Name = "Glow",
                    Texture = texture,
                    Centered = true,
                    ZIndex = 0,
                    Modulate = GlowTint,
                    Material = AdditiveMaterial(),
                    TextureFilter = CanvasItem.TextureFilterEnum.Linear,
                });
                motion.AddChildSafely(new Sprite2D
                {
                    Name = "Sprite",
                    Texture = texture,
                    Centered = true,
                    ZIndex = 1,
                    Modulate = CyanTint,
                    Material = AdditiveMaterial(),
                    TextureFilter = CanvasItem.TextureFilterEnum.Linear,
                });
            }
        }

        SyncVisual(node, data);
        return node;
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        node.Position = Vector2.Zero;
        node.Rotation = 0f;
        node.Size = Vector2.Zero;
        node.CustomMinimumSize = Vector2.Zero;
        node.PivotOffset = Vector2.Zero;
        if (node.GetNodeOrNull<Node2D>("Motion") is not { } motion)
            return;

        motion.Position = data.Position + data.VisualSize * 0.5f;
        motion.Rotation = data.RotationRadians;
        FitSprites(motion, data.VisualSize.X);
    }

    private static void FitSprites(Node2D motion, float extent)
    {
        var sprite = motion.GetNodeOrNull<Sprite2D>("Sprite");
        var glow = motion.GetNodeOrNull<Sprite2D>("Glow");
        var texture = sprite?.Texture ?? glow?.Texture;
        var tex = texture == null ? Vector2.One : texture.GetSize();
        var sx = tex.X < 1f ? 1f : extent / tex.X;
        var sy = tex.Y < 1f ? 1f : extent / tex.Y;
        var fit = new Vector2(sx, sy);
        if (sprite != null)
        {
            sprite.Scale = fit;
            sprite.Modulate = CyanTint;
        }

        if (glow != null)
        {
            glow.Scale = fit * GlowSizeMul;
            glow.Modulate = GlowTint;
        }
    }

    private static float Mod(float value, float period)
    {
        var m = value % period;
        return m < 0f ? m + period : m;
    }

    private static CanvasItemMaterial AdditiveMaterial()
    {
        _additive ??= new CanvasItemMaterial
        {
            BlendMode = CanvasItemMaterial.BlendModeEnum.Add,
            LightMode = CanvasItemMaterial.LightModeEnum.Unshaded,
        };
        return _additive;
    }
}
