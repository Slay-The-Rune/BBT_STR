using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat;

/// <summary>
/// id=62 的死亡粒子星，外加一列蓝色锯齿环境（不是第六种站）。
/// 贴图和青色加色跟 <see cref="DanmakuCeremonialBeastDeathStarBullet"/> 同一张，不走它的吸引追踪。
/// <list type="bullet">
/// <item><see cref="DanmakuCeremonialBeastCryStarKind.Border"/>：钉在框的上下边上。<c>FollowsWorld=false</c>，伤害 0，不可消。没有 FIRST=8。</item>
/// <item><see cref="DanmakuCeremonialBeastCryStarKind.Pair"/>：中带 A/B，同一 X，对称上下摆。振幅到灰线为止，灰线本身不是墙。</item>
/// <item><see cref="DanmakuCeremonialBeastCryStarKind.Opposing"/>：中带 C，一对反向的竖直运动。</item>
/// <item><see cref="DanmakuCeremonialBeastCryStarKind.Orbit"/>：中带 D，三颗绕同一点公转。</item>
/// <item><see cref="DanmakuCeremonialBeastCryStarKind.Conveyor"/>：中带 E（靠上）或 F（靠下）的一列，跟镜头再沿带平移。</item>
/// <item><see cref="DanmakuCeremonialBeastCryStarKind.Narrower"/>：蓝色锯齿。齿尖深度钉死，判定和齿尖重合，不是实心矩形墙。</item>
/// </list>
/// 中带星 FIRST=8，可消。显示高度不超过 <see cref="MaxDisplayHeightPx"/>。
/// </summary>
internal enum DanmakuCeremonialBeastCryStarKind
{
    Border = 0,
    Pair = 1,
    Opposing = 2,
    Orbit = 3,
    Conveyor = 4,
    Narrower = 5,
}

internal sealed class DanmakuCeremonialBeastCryStarRuntime
{
    internal required DanmakuCeremonialBeastCryStarKind Kind { get; init; }

    /// <summary>中带星和锯齿跟 <see cref="DanmakuOrangeSoulGameplay.FakeCamXDr"/>。边框星永远 false。</summary>
    internal required bool FollowsWorld { get; init; }

    /// <summary>出生时的锚点 X（框内坐标）。边框星之后不再改。星用的是中心，锯齿用的是左上角。</summary>
    internal required float AnchorX { get; init; }

    /// <summary>星的中心 Y，或锯齿条的顶边 Y。C 的中心改走 <see cref="CenterY"/>。</summary>
    internal required float BaseY { get; init; }

    internal float EntryCamXDr { get; init; }

    internal float BeltOffset { get; set; }

    /// <summary>沿世界 X 的额外速度（屏幕 px/秒）。正值让偏移往减小的 X 走。边框和 A/B 是 0。</summary>
    internal float BeltSpeedPxPerSec { get; init; }

    /// <summary>带符号。上星为负、下星为正时，同一相位会对称分开（Y 朝下）。</summary>
    internal float BobAmp { get; init; }

    internal float BobOmega { get; init; }

    internal float BobPhase { get; init; }

    internal float Spin { get; set; }

    internal float SpinRate { get; init; }

    internal float Elapsed { get; set; }

    /// <summary>C 的当前中心 Y。在振幅帽之间反弹，不越过灰线。</summary>
    internal float CenterY { get; set; }

    internal float TravelSpeed { get; set; }

    internal float TravelMin { get; set; }

    internal float TravelMax { get; set; }

    internal float OrbitRadius { get; init; }

    internal float OrbitOmega { get; init; }

    internal float OrbitPhase { get; init; }

    /// <summary>锯齿局部三角形，每 3 个点一颗齿。空表示用方形判定。</summary>
    internal Vector2[]? LocalTris { get; init; }
}

internal static class DanmakuCeremonialBeastCryStarBullet
{
    internal const string TypeId = "ceremonial_beast_cry_star";

    internal const float GrazePoints = 1f;

    internal const float HitboxScale = 0.75f;

    /// <summary>60 DR。边框星的显示高度不许超过这个。</summary>
    internal const float MaxDisplayHeightPx = 120f;

    /// <summary>中带星用死亡星的 26 DR，乘心的像素比，仍低于 <see cref="MaxDisplayHeightPx"/>。</summary>
    internal const float MidBandExtentPx =
        DanmakuCeremonialBeastDeathStarBullet.DisplayDr * DanmakuOrangeSoulAssets.PixelScale;

    /// <summary>画出的橙魂高度。蓝锯齿把最窄走廊收到正好这个高度。</summary>
    internal static float DrawnSoulHeightPx =>
        DanmakuOrangeSoulAssets.HeartSourceSize * DanmakuOrangeSoulAssets.PixelScale;

    internal static readonly Color CyanTint = DanmakuCeremonialBeastDeathStarBullet.CyanTint;

    internal static readonly Color GlowTint = DanmakuCeremonialBeastDeathStarBullet.GlowTint;

    internal static readonly Color NarrowerFill = new(0.22f, 0.48f, 1f, 0.94f);

    internal const string TexturePath = DanmakuCeremonialBeastDeathStarBullet.TexturePath;

    private const float GlowSizeMul = 1.45f;

    private static CanvasItemMaterial? _additive;

    /// <summary>
    /// 上下齿尖之间的走廊正好是一颗魂高（草稿的下限）。
    /// 深度因此钉死：<c>(内高 − 魂高) / 2</c>，齿尖不准再往里。
    /// 内高已经不够一颗魂时返回 0，不再往里挤。
    /// </summary>
    internal static float NailIntrusionDepth(float interiorHeight, float soulHeight)
    {
        if (soulHeight <= 0f || interiorHeight <= soulHeight)
            return 0f;

        return (interiorHeight - soulHeight) * 0.5f;
    }

    internal static DanmakuBullet Create(
        DanmakuCeremonialBeastCryStarKind kind,
        Vector2 center,
        float extentPx,
        float entryCamXDr,
        float spin,
        float spinRate,
        float bobAmp,
        float bobOmega,
        float beltSpeedPxPerSec,
        int damage,
        MonsterModel? damageSource,
        float orbitRadius = 0f,
        float orbitOmega = 0f,
        float orbitPhase = 0f,
        float travelSpeed = 0f,
        float travelMin = 0f,
        float travelMax = 0f)
    {
        var border = kind == DanmakuCeremonialBeastCryStarKind.Border;
        extentPx = Mathf.Clamp(extentPx, 8f, MaxDisplayHeightPx);
        var size = new Vector2(extentPx, extentPx);
        var follows = !border;
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = center - size * 0.5f,
            Velocity = Vector2.Zero,
            VisualSize = size,
            HitboxSize = size * HitboxScale,
            TexturePath = TexturePath,
            GrazePoints = border ? 0f : GrazePoints,
            // 边框是装饰：伤害 0、不可消。中带星 FIRST=8，打中就消。
            Indestructible = border,
            Damage = border ? 0 : damage,
            DamageSource = damageSource,
            OutOfBoundsFadeSeconds = null,
            RotationRadians = spin,
            CryStarRuntime = new DanmakuCeremonialBeastCryStarRuntime
            {
                Kind = kind,
                FollowsWorld = follows,
                AnchorX = center.X,
                BaseY = center.Y,
                EntryCamXDr = entryCamXDr,
                BeltSpeedPxPerSec = follows ? beltSpeedPxPerSec : 0f,
                BobAmp = follows ? bobAmp : 0f,
                BobOmega = bobOmega,
                BobPhase = 0f,
                Spin = spin,
                SpinRate = spinRate,
                CenterY = center.Y,
                TravelSpeed = follows ? travelSpeed : 0f,
                TravelMin = travelMin,
                TravelMax = travelMax,
                OrbitRadius = follows ? orbitRadius : 0f,
                OrbitOmega = orbitOmega,
                OrbitPhase = orbitPhase,
            },
        };
    }

    internal static DanmakuBullet CreateNarrower(
        Vector2 topLeft,
        Vector2 size,
        Vector2[] localTris,
        float entryCamXDr,
        int damage,
        MonsterModel? damageSource)
    {
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = topLeft,
            Velocity = Vector2.Zero,
            VisualSize = size,
            HitboxSize = size,
            TexturePath = TexturePath,
            GrazePoints = GrazePoints,
            // 环境锯齿不是可消的中带星。伤害仍是接触的 8，结算不再另打一下。
            Indestructible = true,
            Damage = damage,
            DamageSource = damageSource,
            OutOfBoundsFadeSeconds = null,
            RotationRadians = 0f,
            CryStarRuntime = new DanmakuCeremonialBeastCryStarRuntime
            {
                Kind = DanmakuCeremonialBeastCryStarKind.Narrower,
                FollowsWorld = true,
                AnchorX = topLeft.X,
                BaseY = topLeft.Y,
                EntryCamXDr = entryCamXDr,
                CenterY = topLeft.Y,
                LocalTris = localTris,
            },
        };
    }

    internal static void TickMotion(DanmakuBullet bullet, float delta)
    {
        var rt = bullet.CryStarRuntime;
        if (rt == null)
            return;

        // 边框星钉在框上，自转不吃世界放慢。中带和锯齿跟世界时钟。
        var world = Mathf.Clamp(DanmakuOrangeSoulGameplay.WorldTimeScale, 0f, 1f);
        var dt = rt.FollowsWorld ? delta * world : delta;
        rt.Elapsed += dt;
        rt.Spin += rt.SpinRate * dt;
        if (rt.BeltSpeedPxPerSec != 0f)
            rt.BeltOffset -= rt.BeltSpeedPxPerSec * dt;

        var camDx = 0f;
        if (rt.FollowsWorld)
        {
            camDx = (DanmakuOrangeSoulGameplay.FakeCamXDr - rt.EntryCamXDr)
                * DanmakuOrangeSoulAssets.PixelScale;
        }

        if (rt.Kind == DanmakuCeremonialBeastCryStarKind.Narrower)
        {
            bullet.Position = new Vector2(rt.AnchorX + camDx, rt.BaseY);
            bullet.RotationRadians = 0f;
            return;
        }

        var center = new Vector2(rt.AnchorX + rt.BeltOffset + camDx, rt.BaseY);
        if (rt.Kind == DanmakuCeremonialBeastCryStarKind.Opposing)
        {
            rt.CenterY += rt.TravelSpeed * dt;
            if (rt.CenterY > rt.TravelMax)
            {
                rt.CenterY = rt.TravelMax;
                rt.TravelSpeed = -Mathf.Abs(rt.TravelSpeed);
            }
            else if (rt.CenterY < rt.TravelMin)
            {
                rt.CenterY = rt.TravelMin;
                rt.TravelSpeed = Mathf.Abs(rt.TravelSpeed);
            }

            center.Y = rt.CenterY;
        }
        else if (rt.Kind == DanmakuCeremonialBeastCryStarKind.Orbit && rt.OrbitRadius > 0f)
        {
            var ang = rt.Elapsed * rt.OrbitOmega + rt.OrbitPhase;
            center += new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * rt.OrbitRadius;
        }
        else if (rt.BobAmp != 0f)
        {
            center.Y += Mathf.Sin(rt.Elapsed * rt.BobOmega + rt.BobPhase) * rt.BobAmp;
        }

        bullet.Position = center - bullet.VisualSize * 0.5f;
        bullet.RotationRadians = rt.Spin;
    }

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        var rt = bullet.CryStarRuntime;
        if (rt?.Kind == DanmakuCeremonialBeastCryStarKind.Narrower)
            return new Rect2(bullet.Position, bullet.HitboxSize);

        var visualCenter = bullet.Position + bullet.VisualSize * 0.5f;
        return new Rect2(visualCenter - bullet.HitboxSize * 0.5f, bullet.HitboxSize);
    }

    /// <summary>锯齿按三角形碰，齿间的凹口不挡。星仍是方形。</summary>
    internal static bool TouchesSoul(DanmakuBullet bullet, Rect2 soul)
    {
        var tris = bullet.CryStarRuntime?.LocalTris;
        if (tris == null || tris.Length < 3)
            return DanmakuBulletCollision.Intersects(bullet, soul);

        var origin = bullet.Position;
        for (var i = 0; i + 2 < tris.Length; i += 3)
        {
            if (TriangleHitsRect(origin + tris[i], origin + tris[i + 1], origin + tris[i + 2], soul))
                return true;
        }

        return false;
    }

    internal static Control CreateVisual(DanmakuBullet data)
    {
        var kind = data.CryStarRuntime?.Kind;
        var z = kind switch
        {
            DanmakuCeremonialBeastCryStarKind.Border => 2,
            DanmakuCeremonialBeastCryStarKind.Narrower => 0,
            _ => 1,
        };
        var node = new Control
        {
            Name = $"Bullet_{data.TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = data.VisualSize,
            Size = data.VisualSize,
            PivotOffset = data.VisualSize * 0.5f,
            Position = data.Position,
            Rotation = data.RotationRadians,
            ZIndex = z,
            ClipContents = false,
        };

        if (kind == DanmakuCeremonialBeastCryStarKind.Narrower)
        {
            node.PivotOffset = Vector2.Zero;
            node.Rotation = 0f;
            AddNarrowerPolygons(node, data.CryStarRuntime?.LocalTris);
            return node;
        }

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
        if (data.CryStarRuntime?.Kind == DanmakuCeremonialBeastCryStarKind.Narrower)
        {
            node.PivotOffset = Vector2.Zero;
            node.Rotation = 0f;
            return;
        }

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

    private static void AddNarrowerPolygons(Control node, Vector2[]? tris)
    {
        if (tris == null)
            return;

        var n = 0;
        for (var i = 0; i + 2 < tris.Length; i += 3)
        {
            node.AddChildSafely(new Polygon2D
            {
                Name = $"Tooth{n}",
                Color = NarrowerFill,
                Polygon = [tris[i], tris[i + 1], tris[i + 2]],
                ZIndex = 0,
            });
            n++;
        }
    }

    private static bool TriangleHitsRect(Vector2 a, Vector2 b, Vector2 c, Rect2 rect)
    {
        if (rect.HasPoint(a) || rect.HasPoint(b) || rect.HasPoint(c))
            return true;

        var r0 = rect.Position;
        var r1 = new Vector2(rect.End.X, rect.Position.Y);
        var r2 = rect.End;
        var r3 = new Vector2(rect.Position.X, rect.End.Y);
        if (PointInTri(r0, a, b, c) || PointInTri(r1, a, b, c) || PointInTri(r2, a, b, c) || PointInTri(r3, a, b, c))
            return true;

        return SegmentsHit(a, b, r0, r1) || SegmentsHit(a, b, r1, r2) || SegmentsHit(a, b, r2, r3) || SegmentsHit(a, b, r3, r0)
            || SegmentsHit(b, c, r0, r1) || SegmentsHit(b, c, r1, r2) || SegmentsHit(b, c, r2, r3) || SegmentsHit(b, c, r3, r0)
            || SegmentsHit(c, a, r0, r1) || SegmentsHit(c, a, r1, r2) || SegmentsHit(c, a, r2, r3) || SegmentsHit(c, a, r3, r0);
    }

    private static bool PointInTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        var d1 = Cross(p - a, b - a);
        var d2 = Cross(p - b, c - b);
        var d3 = Cross(p - c, a - c);
        var hasNeg = d1 < 0f || d2 < 0f || d3 < 0f;
        var hasPos = d1 > 0f || d2 > 0f || d3 > 0f;
        return !(hasNeg && hasPos);
    }

    private static bool SegmentsHit(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        var d1 = Cross(b - a, c - a);
        var d2 = Cross(b - a, d - a);
        var d3 = Cross(d - c, a - c);
        var d4 = Cross(d - c, b - c);
        return ((d1 > 0f && d2 < 0f) || (d1 < 0f && d2 > 0f))
            && ((d3 > 0f && d4 < 0f) || (d3 < 0f && d4 > 0f));
    }

    private static float Cross(Vector2 u, Vector2 v) => u.X * v.Y - u.Y * v.X;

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
