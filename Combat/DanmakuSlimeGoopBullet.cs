using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Random;

namespace BBT_STR.Combat;

internal enum DanmakuSlimeGoopKind
{
    Status,
    Clump,
}

/// <summary>
/// 叶史莱姆黏液 / 团块：状态弹飞近灵魂后裂成 3 份散开痕迹；团块弹落地短滑后停。
/// </summary>
internal static class DanmakuSlimeGoopBullet
{
    internal const string TypeId = "slime_goop";

    internal const int SheetFrames = 3;

    internal const int SplitCount = 3;

    internal const float GrazePoints = 2f;

    internal const float StatusRestSeconds = 3f;

    internal const float ClumpRestSeconds = 0.7f;

    internal const float StatusStainAlpha = 0.45f;

    internal const float ClumpStainAlpha = 0.72f;

    internal const float FlyingAlpha = 1f;

    internal const float CarrierVisualScale = 0.78f;

    internal const float PieceVisualScale = 0.5f;

    internal const float ClumpVisualScale = 0.62f;

    internal const float HitboxScale = 0.68f;

    internal const float CarrierSpeedPxPerSec = 280f;

    internal const float SplitNearSoulPx = 62f;

    internal const float SplitMinTravelPx = 28f;

    internal const float SplitFallbackSeconds = 1.15f;

    internal const float MinSplitSlidePx = 52f;

    internal const float MaxSplitSlidePx = 78f;

    internal const float MinSplitSlideSeconds = 0.22f;

    internal const float MaxSplitSlideSeconds = 0.4f;

    private const float SplitSlideSpeedPxPerSec = 210f;

    private const float SplitSpawnGapPx = 16f;

    private const float StainFadeOutSeconds = 0.28f;

    private const float SpinRadiansPerSec = 1.6f;

    private static readonly Vector2 SheetSize = new(188f, 93f);

    private static readonly Vector2 LeafClumpRegionSize = new(112f, 50f);

    private static readonly Vector2 TwigClumpRegionSize = new(123f, 55f);

    internal static DanmakuBullet CreateStatusCarrier(
        Vector2 startCenter,
        Vector2 landCenter,
        float flightSeconds,
        int frame,
        ulong? aimSoulNetId) =>
        Create(
            startCenter,
            landCenter,
            slideEnd: landCenter,
            flightSeconds,
            slideSeconds: 0.08f,
            StatusRestSeconds,
            frame,
            damage: 0,
            DanmakuSlimeGoopKind.Status,
            isCarrier: true,
            isPiece: false,
            aimSoulNetId,
            useTwigClump: false,
            farSplitArmed: false);

    internal static DanmakuBullet CreateStatusPiece(
        Vector2 origin,
        Vector2 slideEnd,
        float slideSeconds,
        int frame) =>
        Create(
            origin,
            origin,
            slideEnd,
            flightSeconds: 0f,
            slideSeconds,
            StatusRestSeconds,
            frame,
            damage: 0,
            DanmakuSlimeGoopKind.Status,
            isCarrier: false,
            isPiece: true,
            aimSoulNetId: null,
            useTwigClump: false,
            farSplitArmed: false);

    internal static DanmakuBullet CreateStatusLob(
        Vector2 startCenter,
        Vector2 landCenter,
        Vector2 slideEnd,
        float flightSeconds,
        float slideSeconds,
        int frame,
        ulong? aimSoulNetId) =>
        Create(
            startCenter,
            landCenter,
            slideEnd,
            flightSeconds,
            slideSeconds,
            StatusRestSeconds,
            frame,
            damage: 0,
            DanmakuSlimeGoopKind.Status,
            isCarrier: false,
            isPiece: false,
            aimSoulNetId,
            useTwigClump: false,
            farSplitArmed: false);

    internal static DanmakuBullet CreateClump(
        Vector2 startCenter,
        Vector2 landCenter,
        Vector2 slideEnd,
        float flightSeconds,
        float slideSeconds,
        int damage,
        bool useTwigVisual = false,
        bool farSplitArmed = false,
        ulong? aimSoulNetId = null) =>
        Create(
            startCenter,
            landCenter,
            slideEnd,
            flightSeconds,
            slideSeconds,
            ClumpRestSeconds,
            frame: 0,
            damage,
            DanmakuSlimeGoopKind.Clump,
            isCarrier: false,
            isPiece: false,
            aimSoulNetId,
            useTwigClump: useTwigVisual,
            farSplitArmed);

    private static DanmakuBullet Create(
        Vector2 startCenter,
        Vector2 landCenter,
        Vector2 slideEnd,
        float flightSeconds,
        float slideSeconds,
        float restSeconds,
        int frame,
        int damage,
        DanmakuSlimeGoopKind kind,
        bool isCarrier,
        bool isPiece,
        ulong? aimSoulNetId,
        bool useTwigClump,
        bool farSplitArmed)
    {
        var visual = ResolveVisualSize(kind, isPiece, useTwigClump);
        var texturePath = kind == DanmakuSlimeGoopKind.Clump
            ? (useTwigClump ? DanmakuBulletAssets.TwigSlimeMAtlas : DanmakuBulletAssets.LeafSlimeMAtlas)
            : DanmakuBulletAssets.SlimeClumps;
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = startCenter - visual * 0.5f,
            Velocity = Vector2.Zero,
            VisualSize = visual,
            HitboxSize = visual * HitboxScale,
            TexturePath = texturePath,
            GrazePoints = GrazePoints,
            Indestructible = false,
            Damage = Math.Max(0, damage),
            SlimeGoopRuntime = new DanmakuSlimeGoopRuntime
            {
                Kind = kind,
                IsCarrier = isCarrier,
                AimSoulNetId = aimSoulNetId,
                UseTwigClump = useTwigClump,
                FarSplitArmed = farSplitArmed,
                StartCenter = startCenter,
                LandCenter = landCenter,
                SlideEnd = slideEnd,
                FlightSeconds = isPiece ? 0f : Mathf.Max(0.08f, flightSeconds),
                SlideSeconds = Mathf.Max(0.08f, slideSeconds),
                RestSeconds = Mathf.Max(0.2f, restSeconds),
                Frame = Mathf.Clamp(frame, 0, SheetFrames - 1),
                IsStain = isPiece,
            },
        };
    }

    internal static bool IsStatus(DanmakuBullet bullet) =>
        bullet.TypeId == TypeId && bullet.SlimeGoopRuntime is not { Kind: DanmakuSlimeGoopKind.Clump };

    internal static void TickMotion(DanmakuBullet bullet, float delta)
    {
        var rt = bullet.SlimeGoopRuntime;
        if (rt == null)
            return;

        rt.Elapsed += delta;
        if (rt.IsCarrier)
        {
            TickCarrierChase(bullet, rt, delta);
            return;
        }

        if (!rt.IsStain)
        {
            var duration = Mathf.Max(rt.FlightSeconds, 0.0001f);
            var t = Mathf.Clamp(rt.Elapsed / duration, 0f, 1f);
            var eased = 1f - (1f - t) * (1f - t);
            var center = rt.StartCenter.Lerp(rt.LandCenter, eased);
            bullet.Position = center - bullet.VisualSize * 0.5f;
            var travel = rt.LandCenter - rt.StartCenter;
            if (rt.Kind == DanmakuSlimeGoopKind.Clump && travel.LengthSquared() > 1f)
                bullet.RotationRadians = travel.Angle();
            else
                bullet.RotationRadians += SpinRadiansPerSec * delta;

            if (t >= 1f)
                rt.IsStain = true;

            return;
        }

        var stainElapsed = rt.Elapsed - rt.FlightSeconds;
        Vector2 now;
        if (stainElapsed < rt.SlideSeconds)
        {
            var u = Mathf.Clamp(stainElapsed / rt.SlideSeconds, 0f, 1f);
            var slideEase = 1f - (1f - u) * (1f - u);
            now = rt.LandCenter.Lerp(rt.SlideEnd, slideEase);
        }
        else
        {
            now = rt.SlideEnd;
        }

        bullet.Position = now - bullet.VisualSize * 0.5f;
    }

    internal static bool TickLifetime(DanmakuBullet bullet)
    {
        var rt = bullet.SlimeGoopRuntime;
        if (rt is not { IsStain: true })
            return false;

        return rt.Elapsed - rt.FlightSeconds >= rt.SlideSeconds + rt.RestSeconds;
    }

    internal static bool ShouldSplit(DanmakuBullet bullet, Rect2 playableBounds)
    {
        var rt = bullet.SlimeGoopRuntime;
        if (rt is not { IsCarrier: true } || bullet.Consumed)
            return false;

        var center = bullet.Position + bullet.VisualSize * 0.5f;
        var traveled = rt.StartCenter.DistanceTo(center);
        if (traveled < SplitMinTravelPx && rt.Elapsed < 0.16f)
            return false;

        if (playableBounds.HasPoint(center))
        {
            var aim = TryResolveAimField(rt, center);
            if (aim != null && center.DistanceTo(aim.Value) <= SplitNearSoulPx)
                return true;
        }

        return rt.Elapsed >= SplitFallbackSeconds;
    }

    internal static void SpawnSplitPieces(DanmakuBulletField field, DanmakuBullet parent, Rect2 bounds)
    {
        var center = parent.Position + parent.VisualSize * 0.5f;
        var rng = parent.DamageSource?.Rng ?? Rng.Chaotic;
        var synchronized = parent.NetworkId?.CreateRandom("slime-split-motion");
        float NextFloat() => synchronized?.NextSingle() ?? rng.NextFloat();
        var spin = NextFloat() * Mathf.Tau;
        var pad = new Vector2(18f, 18f);
        for (var i = 0; i < SplitCount; i++)
        {
            var dir = Vector2.FromAngle(spin + i * (Mathf.Tau / SplitCount));
            var dist = Mathf.Lerp(MinSplitSlidePx, MaxSplitSlidePx, NextFloat());
            var origin = ClampInside(bounds, center + dir * SplitSpawnGapPx, pad);
            var slideEnd = ClampInside(bounds, center + dir * dist, pad);
            var slideSeconds = Mathf.Clamp(
                origin.DistanceTo(slideEnd) / SplitSlideSpeedPxPerSec,
                MinSplitSlideSeconds,
                MaxSplitSlideSeconds);
            field.SpawnChild(CreateStatusPiece(origin, slideEnd, slideSeconds, frame: i), parent, "slime-status-piece", (uint)i);
        }
    }

    internal const float FarSplitSoulPx = 132f;

    internal static bool ShouldFarSplit(DanmakuBullet bullet, Rect2 playableBounds)
    {
        var rt = bullet.SlimeGoopRuntime;
        if (rt is not { FarSplitArmed: true, IsStain: false } || bullet.Consumed)
            return false;

        var center = bullet.Position + bullet.VisualSize * 0.5f;
        if (!playableBounds.HasPoint(center))
            return false;

        if (rt.StartCenter.DistanceTo(center) < 40f)
            return false;

        var soul = TryResolveAimField(rt, center);
        return soul != null && center.DistanceTo(soul.Value) >= FarSplitSoulPx;
    }

    internal static void SpawnFarSplitPair(DanmakuBulletField field, DanmakuBullet parent, Rect2 bounds)
    {
        var rt = parent.SlimeGoopRuntime;
        if (rt == null)
            return;

        var center = parent.Position + parent.VisualSize * 0.5f;
        var inbound = rt.LandCenter - center;
        var dir = inbound.LengthSquared() > 1f ? inbound.Normalized() : Vector2.Left;
        var perp = new Vector2(-dir.Y, dir.X);
        var pad = new Vector2(18f, 18f);
        for (var i = 0; i < 2; i++)
        {
            var sign = i == 0 ? -1f : 1f;
            var land = ClampInside(bounds, rt.LandCenter + perp * sign * 52f, pad);
            var slideEnd = ClampInside(bounds, land + dir * 16f + perp * sign * 12f, pad);
            var flight = Mathf.Clamp(center.DistanceTo(land) / 460f, 0.12f, 0.34f);
            field.SpawnChild(
                CreateClump(
                    center,
                    land,
                    slideEnd,
                    flight,
                    slideSeconds: 0.16f,
                    parent.Damage,
                    rt.UseTwigClump,
                    farSplitArmed: false,
                    rt.AimSoulNetId),
                parent, "slime-far-split", (uint)i);
        }
    }

    private static void TickCarrierChase(DanmakuBullet bullet, DanmakuSlimeGoopRuntime rt, float delta)
    {
        var center = bullet.Position + bullet.VisualSize * 0.5f;
        var target = TryResolveAimField(rt, center) ?? rt.LandCenter;
        var to = target - center;
        var dist = to.Length();
        var step = CarrierSpeedPxPerSec * delta;
        if (dist <= step || dist <= 0.001f)
            center = target;
        else
            center += to / dist * step;

        bullet.Position = center - bullet.VisualSize * 0.5f;
        bullet.RotationRadians += SpinRadiansPerSec * delta;
    }

    private static Vector2? TryResolveAimField(DanmakuSlimeGoopRuntime rt, Vector2 from)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return null;

        if (rt.AimSoulNetId is ulong netId)
        {
            var aimed = arena.TryGetSoulForNetId(netId);
            if (IsUsableSoul(aimed))
                return DanmakuCoordBridge.TryGlobalToBulletField(aimed!.GetGlobalHitboxCenter());
        }

        Vector2? nearest = null;
        var best = float.MaxValue;
        foreach (var soul in arena.Souls)
        {
            if (!IsUsableSoul(soul))
                continue;

            var pos = DanmakuCoordBridge.TryGlobalToBulletField(soul.GetGlobalHitboxCenter());
            if (pos == null)
                continue;

            var d = from.DistanceSquaredTo(pos.Value);
            if (d >= best)
                continue;

            best = d;
            nearest = pos;
        }

        return nearest;
    }

    private static bool IsUsableSoul(DanmakuSoul? soul) =>
        soul is { ParticipatesInDanmaku: true }
        && GodotObject.IsInstanceValid(soul.Node);

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        var visualCenter = bullet.Position + bullet.VisualSize * 0.5f;
        return new Rect2(visualCenter - bullet.HitboxSize * 0.5f, bullet.HitboxSize);
    }

    internal static bool CanGreenBlock(DanmakuBullet bullet) =>
        bullet.SlimeGoopRuntime is not { IsStain: true };

    internal static Control CreateVisual(DanmakuBullet data)
    {
        var node = new Control
        {
            Name = $"Bullet_{TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = data.VisualSize,
            Size = data.VisualSize,
            PivotOffset = data.VisualSize * 0.5f,
            Position = data.Position,
            Rotation = data.RotationRadians,
        };

        var texture = data.SlimeGoopRuntime?.Kind == DanmakuSlimeGoopKind.Clump
            ? CreateClumpAtlasTexture(data)
            : CreateAtlasTexture(data.SlimeGoopRuntime?.Frame ?? 0);
        if (texture != null)
        {
            node.AddChildSafely(new TextureRect
            {
                Name = "Sprite",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                Size = data.VisualSize,
            });
        }

        SyncVisual(node, data);
        return node;
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        node.PivotOffset = data.VisualSize * 0.5f;
        node.Rotation = data.RotationRadians;
        node.Position = data.Position;
        node.Modulate = Colors.White with { A = ResolveAlpha(data) };
    }

    internal static Task ApplySlimedAsync(Creature target) =>
        target.IsDead ? Task.CompletedTask
            : CardPileCmd.AddToCombatAndPreview<Slimed>(target, PileType.Discard, 1, null);

    internal static Texture2D? CreateAtlasTexture(int frame)
    {
        if (!ResourceLoader.Exists(DanmakuBulletAssets.SlimeClumps))
            return null;

        var source = GD.Load<Texture2D>(DanmakuBulletAssets.SlimeClumps);
        if (source == null)
            return null;

        var width = source.GetWidth();
        var height = source.GetHeight();
        if (width < SheetFrames || height <= 0)
            return source;

        var frameW = width / (float)SheetFrames;
        var clamped = Mathf.Clamp(frame, 0, SheetFrames - 1);
        return new AtlasTexture
        {
            Atlas = source,
            Region = new Rect2(frameW * clamped, 0f, frameW, height),
            FilterClip = true,
        };
    }

    internal static Texture2D? CreateClumpAtlasTexture(DanmakuBullet? data = null)
    {
        var useTwig = data?.SlimeGoopRuntime?.UseTwigClump == true;
        var path = useTwig ? DanmakuBulletAssets.TwigSlimeMAtlas : DanmakuBulletAssets.LeafSlimeMAtlas;
        var region = useTwig
            ? DanmakuBulletAssets.TwigSlimeMProjectileRegion
            : DanmakuBulletAssets.LeafSlimeMProjectileRegion;
        if (!ResourceLoader.Exists(path))
            return CreateAtlasTexture(0);

        var source = GD.Load<Texture2D>(path);
        if (source == null)
            return CreateAtlasTexture(0);

        return new AtlasTexture
        {
            Atlas = source,
            Region = region,
            FilterClip = true,
        };
    }

    private static float ResolveAlpha(DanmakuBullet bullet)
    {
        var rt = bullet.SlimeGoopRuntime;
        if (rt is not { IsStain: true })
            return FlyingAlpha;

        var stainElapsed = rt.Elapsed - rt.FlightSeconds;
        var total = rt.SlideSeconds + rt.RestSeconds;
        var fade = 1f;
        if (stainElapsed > total - StainFadeOutSeconds)
        {
            var u = Mathf.Clamp((total - stainElapsed) / StainFadeOutSeconds, 0f, 1f);
            fade = u;
        }

        var baseAlpha = rt.Kind == DanmakuSlimeGoopKind.Clump ? ClumpStainAlpha : StatusStainAlpha;
        return baseAlpha * fade;
    }

    private static Vector2 ResolveVisualSize(DanmakuSlimeGoopKind kind, bool isPiece, bool useTwigClump)
    {
        if (kind == DanmakuSlimeGoopKind.Clump)
        {
            var region = useTwigClump ? TwigClumpRegionSize : LeafClumpRegionSize;
            return region * ClumpVisualScale;
        }

        var frame = new Vector2(SheetSize.X / SheetFrames, SheetSize.Y);
        if (ResourceLoader.Exists(DanmakuBulletAssets.SlimeClumps))
        {
            var source = GD.Load<Texture2D>(DanmakuBulletAssets.SlimeClumps);
            if (source != null)
                frame = new Vector2(source.GetWidth() / (float)SheetFrames, source.GetHeight());
        }

        var scale = isPiece ? PieceVisualScale : CarrierVisualScale;
        return frame * scale;
    }

    private static Vector2 ClampInside(Rect2 bounds, Vector2 point, Vector2 pad)
    {
        return new Vector2(
            Mathf.Clamp(point.X, bounds.Position.X + pad.X, bounds.End.X - pad.X),
            Mathf.Clamp(point.Y, bounds.Position.Y + pad.Y, bounds.End.Y - pad.Y));
    }
}

internal sealed class DanmakuSlimeGoopRuntime
{
    internal DanmakuSlimeGoopKind Kind { get; init; }

    internal bool IsCarrier { get; init; }

    internal ulong? AimSoulNetId { get; init; }

    internal bool UseTwigClump { get; init; }

    internal bool FarSplitArmed { get; init; }

    internal Vector2 StartCenter { get; init; }

    internal Vector2 LandCenter { get; init; }

    internal Vector2 SlideEnd { get; init; }

    internal float FlightSeconds { get; init; }

    internal float SlideSeconds { get; init; }

    internal float RestSeconds { get; init; }

    internal int Frame { get; init; }

    internal float Elapsed { get; set; }

    internal bool IsStain { get; set; }
}
