using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat;

/// <summary>
/// id=62 的死亡粒子星。贴图和青色加色跟 <see cref="DanmakuCeremonialBeastDeathStarBullet"/> 同一张，
/// 不走它的吸引追踪。三层分开：
/// <list type="bullet">
/// <item><see cref="DanmakuCeremonialBeastCryStarKind.Border"/>：钉在框的上下边上，不跟镜头。</item>
/// <item><see cref="DanmakuCeremonialBeastCryStarKind.Pair"/>：中带同一 X 的上下一对，跟镜头，并反向上下移动。</item>
/// <item><see cref="DanmakuCeremonialBeastCryStarKind.Conveyor"/>：中带靠某一边的一列，跟镜头，再沿边传送。</item>
/// </list>
/// 显示高度不超过 <see cref="MaxDisplayHeightPx"/>。可消，接触伤害由调用方写入（d=0 是 8）。
/// </summary>
internal enum DanmakuCeremonialBeastCryStarKind
{
    Border = 0,
    Pair = 1,
    Conveyor = 2,
}

internal sealed class DanmakuCeremonialBeastCryStarRuntime
{
    internal required DanmakuCeremonialBeastCryStarKind Kind { get; init; }

    /// <summary>中带星跟 <see cref="DanmakuOrangeSoulGameplay.FakeCamXDr"/>。边框星永远 false。</summary>
    internal required bool FollowsWorld { get; init; }

    /// <summary>出生时的中心 X（框内坐标）。边框星之后不再改。</summary>
    internal required float AnchorX { get; init; }

    /// <summary>中心 Y。中带星再叠上下摆动。</summary>
    internal required float BaseY { get; init; }

    internal float EntryCamXDr { get; init; }

    internal float BeltOffset { get; set; }

    /// <summary>传送带沿世界 X 的额外速度（屏幕 px/秒，向减小的 X）。边框和 A/B 是 0。</summary>
    internal float BeltSpeedPxPerSec { get; init; }

    /// <summary>带符号。上星为正、下星为负，同一相位就会反向。</summary>
    internal float BobAmp { get; init; }

    internal float BobOmega { get; init; }

    internal float BobPhase { get; init; }

    internal float Spin { get; set; }

    internal float SpinRate { get; init; }

    internal float Elapsed { get; set; }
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

    internal static readonly Color CyanTint = DanmakuCeremonialBeastDeathStarBullet.CyanTint;

    internal static readonly Color GlowTint = DanmakuCeremonialBeastDeathStarBullet.GlowTint;

    internal const string TexturePath = DanmakuCeremonialBeastDeathStarBullet.TexturePath;

    private const float GlowSizeMul = 1.45f;

    private static CanvasItemMaterial? _additive;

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
        MonsterModel? damageSource)
    {
        extentPx = Mathf.Clamp(extentPx, 8f, MaxDisplayHeightPx);
        var size = new Vector2(extentPx, extentPx);
        var follows = kind != DanmakuCeremonialBeastCryStarKind.Border;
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
                FollowsWorld = follows,
                AnchorX = center.X,
                BaseY = center.Y,
                EntryCamXDr = entryCamXDr,
                BeltSpeedPxPerSec = follows ? beltSpeedPxPerSec : 0f,
                BobAmp = follows ? bobAmp : 0f,
                BobOmega = bobOmega,
                Spin = spin,
                SpinRate = spinRate,
            },
        };
    }

    internal static void TickMotion(DanmakuBullet bullet, float delta)
    {
        var rt = bullet.CryStarRuntime;
        if (rt == null)
            return;

        // 边框星钉在框上，自转不吃世界放慢。中带星的摆动和传送带跟世界时钟。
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

        var bob = rt.BobAmp == 0f
            ? 0f
            : Mathf.Sin(rt.Elapsed * rt.BobOmega + rt.BobPhase) * rt.BobAmp;
        var center = new Vector2(rt.AnchorX + rt.BeltOffset + camDx, rt.BaseY + bob);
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
        var z = data.CryStarRuntime?.Kind == DanmakuCeremonialBeastCryStarKind.Border ? 2 : 1;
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
            Material = AdditiveMaterial(),
        };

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
