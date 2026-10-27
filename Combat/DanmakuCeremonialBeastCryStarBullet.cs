using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat;

/// <summary>
/// id=62 中带的死亡粒子星。边框四芒星不是子弹，蓝锯齿这一层不存在。
/// 贴图和青色加色跟 <see cref="DanmakuCeremonialBeastDeathStarBullet"/> 同一张，不走它的吸引追踪。
/// <list type="bullet">
/// <item><see cref="DanmakuCeremonialBeastCryStarKind.Pair"/>：①②，同一 X，上下对称，竖直方向相反。</item>
/// <item><see cref="DanmakuCeremonialBeastCryStarKind.Opposing"/>：一对星，中点都在水平中线上，相向再分开。</item>
/// <item><see cref="DanmakuCeremonialBeastCryStarKind.Orbit"/>：三颗绕中线上同一点，120° 公转。</item>
/// <item><see cref="DanmakuCeremonialBeastCryStarKind.Conveyor"/>：竖直传送带。正速度向下，离开框的一侧就从对面绕回来。</item>
/// </list>
/// 全部跟镜头，FIRST=8，可消。显示高度不超过 <see cref="MaxDisplayHeightPx"/>。
/// </summary>
internal enum DanmakuCeremonialBeastCryStarKind
{
    Pair = 1,
    Opposing = 2,
    Orbit = 3,
    Conveyor = 4,
}

internal sealed class DanmakuCeremonialBeastCryStarRuntime
{
    internal required DanmakuCeremonialBeastCryStarKind Kind { get; init; }

    /// <summary>中带星跟 <see cref="DanmakuOrangeSoulGameplay.FakeCamXDr"/>。边框星不走这里。</summary>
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

    internal float OrbitRadius { get; init; }

    internal float OrbitOmega { get; init; }

    internal float OrbitPhase { get; init; }

    /// <summary>传送带绕回的长度。0 表示不绕。</summary>
    internal float LoopPeriod { get; init; }

    /// <summary>传送带出生 Y，加上 <see cref="BeltOffset"/> 之后按周期取余。</summary>
    internal float LoopOffset { get; init; }
}

internal static class DanmakuCeremonialBeastCryStarBullet
{
    internal const string TypeId = "ceremonial_beast_cry_star";

    internal const float GrazePoints = 1f;

    internal const float HitboxScale = 0.75f;

    /// <summary>60 DR。边框星的显示直径也不许超过这个，也就是 3 倍魂高。</summary>
    internal const float MaxDisplayHeightPx = 120f;

    /// <summary>
    /// Mid-band stations ①–⑥ only: death-star 26 DR × pixel scale × <see cref="MidBandSizeScale"/> (78px).
    /// Initial size before this scale is 52px. Still under <see cref="MaxDisplayHeightPx"/>, so sprite and hitbox are both 1.5×.
    /// Border stars read <see cref="MaxDisplayHeightPx"/> and are not scaled.
    /// </summary>
    internal const float MidBandSizeScale = 1.5f;

    /// <summary>
    /// Vertical displacement rate for mid-band stations ①–⑥.
    /// Multiplies bob frequency, conveyor belt speed, and orbit angular speed (that angle is what carries them on Y).
    /// Bob amplitude stays at the initial swing so the path does not grow into the border.
    /// FakeCam X follow, deer contact, and rewind stay at 1×.
    /// </summary>
    internal const float MidBandYSpeedScale = 3f;

    internal const float MidBandExtentPx =
        DanmakuCeremonialBeastDeathStarBullet.DisplayDr * DanmakuOrangeSoulAssets.PixelScale * MidBandSizeScale;

    /// <summary>画出的橙魂高度。传送带相邻两颗的中心距是这个的 3 倍。</summary>
    internal static float DrawnSoulHeightPx =>
        DanmakuOrangeSoulAssets.HeartSourceSize * DanmakuOrangeSoulAssets.PixelScale;

    /// <summary>120px。一颗离开框，下一颗从对面进来。</summary>
    internal static float ConveyorGapPx => DrawnSoulHeightPx * 3f;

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
        float loopOffset = 0f)
    {
        var extent = Mathf.Clamp(MidBandExtentPx, 8f, MaxDisplayHeightPx);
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
            Indestructible = false,
            Damage = damage,
            DamageSource = damageSource,
            OutOfBoundsFadeSeconds = null,
            RotationRadians = spin,
            CryStarRuntime = new DanmakuCeremonialBeastCryStarRuntime
            {
                Kind = kind,
                FollowsWorld = true,
                AnchorX = center.X,
                BaseY = center.Y,
                EntryCamXDr = entryCamXDr,
                BeltSpeedPxPerSec = beltSpeedPxPerSec,
                BobAmp = bobAmp,
                BobOmega = bobOmega,
                BobPhase = 0f,
                Spin = spin,
                SpinRate = spinRate,
                OrbitRadius = orbitRadius,
                OrbitOmega = orbitOmega,
                OrbitPhase = orbitPhase,
                LoopPeriod = loopPeriod,
                LoopOffset = loopOffset,
            },
        };
    }

    internal static void TickMotion(DanmakuBullet bullet, float delta)
    {
        var rt = bullet.CryStarRuntime;
        if (rt == null)
            return;

        var world = Mathf.Clamp(DanmakuOrangeSoulGameplay.WorldTimeScale, 0f, 1f);
        var dt = rt.FollowsWorld ? delta * world : delta;
        rt.Elapsed += dt;
        rt.Spin += rt.SpinRate * dt;
        if (rt.BeltSpeedPxPerSec != 0f)
            rt.BeltOffset += rt.BeltSpeedPxPerSec * MidBandYSpeedScale * dt;

        var camDx = 0f;
        if (rt.FollowsWorld)
        {
            // WorldTimeScale is already baked into FakeCamXDr. This follow stays 1×.
            camDx = (DanmakuOrangeSoulGameplay.FakeCamXDr - rt.EntryCamXDr)
                * DanmakuOrangeSoulAssets.PixelScale;
        }

        var x = rt.AnchorX + camDx;
        float y;
        if (rt.Kind == DanmakuCeremonialBeastCryStarKind.Conveyor && rt.LoopPeriod > 1f)
        {
            y = Mod(rt.LoopOffset + rt.BeltOffset, rt.LoopPeriod);
        }
        else if (rt.Kind == DanmakuCeremonialBeastCryStarKind.Orbit && rt.OrbitRadius > 0f)
        {
            // Angular speed drives the Y travel (and the local orbit X). It is not FakeCam scroll.
            var ang = rt.Elapsed * rt.OrbitOmega * MidBandYSpeedScale + rt.OrbitPhase;
            x += Mathf.Cos(ang) * rt.OrbitRadius;
            y = rt.BaseY + Mathf.Sin(ang) * rt.OrbitRadius;
        }
        else
        {
            y = rt.BaseY;
            if (rt.BobAmp != 0f)
                y += Mathf.Sin(rt.Elapsed * rt.BobOmega * MidBandYSpeedScale + rt.BobPhase) * rt.BobAmp;
        }

        var center = new Vector2(x, y);
        bullet.Position = center - bullet.VisualSize * 0.5f;
        bullet.RotationRadians = rt.Spin;
    }

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        var visualCenter = bullet.Position + bullet.VisualSize * 0.5f;
        return new Rect2(visualCenter - bullet.HitboxSize * 0.5f, bullet.HitboxSize);
    }

    internal static Control CreateVisual(DanmakuBullet data)
    {
        var node = new Control
        {
            Name = $"Bullet_{data.TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = data.VisualSize,
            Size = data.VisualSize,
            PivotOffset = data.VisualSize * 0.5f,
            Position = data.Position,
            Rotation = data.RotationRadians,
            ZIndex = 1,
            ClipContents = false,
        };

        node.Material = AdditiveMaterial();
        if (ResourceLoader.Exists(TexturePath))
        {
            var texture = GD.Load<Texture2D>(TexturePath);
            if (texture != null)
            {
                var glowSize = data.VisualSize * GlowSizeMul;
                node.AddChildSafely(new TextureRect
                {
                    Name = "Glow",
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    Texture = texture,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.Scale,
                    Size = glowSize,
                    Position = (data.VisualSize - glowSize) * 0.5f,
                    PivotOffset = glowSize * 0.5f,
                    Modulate = GlowTint,
                    Material = AdditiveMaterial(),
                });
                node.AddChildSafely(new TextureRect
                {
                    Name = "Sprite",
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    Texture = texture,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.Scale,
                    Size = data.VisualSize,
                    PivotOffset = data.VisualSize * 0.5f,
                    Material = AdditiveMaterial(),
                });
            }
        }

        SyncVisual(node, data);
        return node;
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        node.Position = data.Position;
        node.Size = data.VisualSize;
        node.CustomMinimumSize = data.VisualSize;
        node.PivotOffset = data.VisualSize * 0.5f;
        node.Rotation = data.RotationRadians;

        if (node.GetNodeOrNull<TextureRect>("Sprite") is { } sprite)
        {
            sprite.Size = data.VisualSize;
            sprite.PivotOffset = data.VisualSize * 0.5f;
            sprite.Modulate = CyanTint;
        }

        if (node.GetNodeOrNull<TextureRect>("Glow") is { } glow)
        {
            var glowSize = data.VisualSize * GlowSizeMul;
            glow.Size = glowSize;
            glow.Position = (data.VisualSize - glowSize) * 0.5f;
            glow.PivotOffset = glowSize * 0.5f;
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
