using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace BBT_STR.Combat;

internal enum DanmakuSlimeGoopKind
{
    /// <summary>黏液：0 伤，碰到往弃牌堆塞 1 张黏液。落地成一滩还会粘人。</summary>
    Status,

    /// <summary>团块：招式伤害。只有飞行和落地那一下砸人，摊开以后只是痕迹。</summary>
    Clump,
}

/// <summary>吐一颗黏液弹要的全部参数。落点由瞄准那边算好。</summary>
internal readonly record struct DanmakuSlimeShot(
    Vector2 Start,
    Vector2 Target,
    float FlightSeconds,
    float Gravity,
    float Scale,
    DanmakuSlimeGoopKind Kind,
    int Damage,
    bool SplitNearSoul,
    ulong? AimSoulNetId,
    float RestSeconds);

/// <summary>
/// 史莱姆吐出的黏液弹，贴图统一用 <see cref="DanmakuBulletAssets.SlimeBullet"/>。
/// <para>飞行：真抛物线（重力朝下），圆头朝前、尾巴拖在后面，越快拉得越长；刚吐出时从小鼓到正常大小。</para>
/// <para>落地：先被拍成扁饼再弹回一滩（阻尼弹簧），带着落地速度的一部分打滑、靠摩擦停下；同时溅出几滴。团块再加轻微震屏。</para>
/// </summary>
internal static class DanmakuSlimeGoopBullet
{
    internal const string TypeId = "slime_goop";

    internal const float GrazePoints = 2f;

    internal const float StatusRestSeconds = 3f;

    internal const float ClumpRestSeconds = 0.9f;

    /// <summary>贴图原始尺寸。</summary>
    private static readonly Vector2 BaseSize = new(48f, 111f);

    private const float PopSeconds = 0.09f;

    private const float PopStartScale = 0.35f;

    /// <summary>速度到这个值时拉伸到顶。</summary>
    private const float StretchFullSpeed = 650f;

    private const float StretchMax = 0.26f;

    /// <summary>落地后保留多少落地速度去打滑。</summary>
    private const float StatusSlideCarry = 0.26f;

    private const float ClumpSlideCarry = 0.34f;

    private const float MaxSlideSpeed = 260f;

    /// <summary>打滑摩擦，指数衰减（1/秒）。</summary>
    private const float SlideFriction = 7.5f;

    /// <summary>摊开后的形状（相对贴图）：横向 1.45 倍、沿落地方向压到 0.47。</summary>
    private static readonly Vector2 PuddleScale = new(1.45f, 0.47f);

    /// <summary>砸地那一帧：先拍得更扁更宽。</summary>
    private static readonly Vector2 ImpactScale = new(2.05f, 0.28f);

    private const float SplatSpringHz = 3.8f;

    private const float SplatSpringDecay = 9f;

    /// <summary>落地后多久从不透明降到痕迹透明度。</summary>
    private const float StainSettleSeconds = 0.3f;

    private const float StatusStainAlpha = 0.62f;

    private const float ClumpStainAlpha = 0.72f;

    private const float FadeOutSeconds = 0.35f;

    /// <summary>团块落地后这么久内还会砸人。</summary>
    private const float ClumpImpactHitSeconds = 0.3f;

    private const int DropCount = 5;

    private const float DropLifeSeconds = 0.34f;

    private const float DropDecay = 6.5f;

    /// <summary>近魂分裂：离灵魂多近、飞了多少比例之后才裂。</summary>
    private const float SplitNearSoulPx = 64f;

    private const float SplitMinProgress = 0.4f;

    private const int SplitCount = 3;

    private const float SplitPieceScale = 0.55f;

    private const float SplitPieceFlightSeconds = 0.26f;

    private const float SplitPieceGravity = 900f;

    internal static DanmakuBullet Create(DanmakuSlimeShot shot)
    {
        var size = BaseSize * shot.Scale;
        var flight = Mathf.Max(0.08f, shot.FlightSeconds);
        var gravity = new Vector2(0f, shot.Gravity);
        var launch = (shot.Target - shot.Start - 0.5f * gravity * flight * flight) / flight;
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = shot.Start - size * 0.5f,
            Velocity = Vector2.Zero,
            VisualSize = size,
            HitboxSize = new Vector2(size.X, size.X) * 0.72f,
            TexturePath = DanmakuBulletAssets.SlimeBullet,
            GrazePoints = GrazePoints,
            Indestructible = false,
            Damage = shot.Kind == DanmakuSlimeGoopKind.Clump ? Math.Max(1, shot.Damage) : 0,
            RotationRadians = launch.Angle() - Mathf.Pi * 0.5f,
            SlimeGoopRuntime = new DanmakuSlimeGoopRuntime
            {
                Kind = shot.Kind,
                Start = shot.Start,
                Target = shot.Target,
                Launch = launch,
                Gravity = gravity,
                FlightSeconds = flight,
                RestSeconds = Mathf.Max(0.2f, shot.RestSeconds),
                SplitNearSoul = shot.SplitNearSoul,
                AimSoulNetId = shot.AimSoulNetId,
                Center = shot.Start,
                Heading = launch,
                Seed = (int)(shot.Start.X * 31f + shot.Target.Y * 17f),
            },
        };
    }

    /// <summary>给定距离要飞多久。慢一点的弧线留出读招时间，近距离也别瞬间到。</summary>
    internal static float FlightSecondsFor(float distance, float pxPerSecond, float min, float max) =>
        Mathf.Clamp(distance / Mathf.Max(1f, pxPerSecond), min, max);

    internal static bool IsStatus(DanmakuBullet bullet) =>
        bullet.TypeId == TypeId && bullet.SlimeGoopRuntime is { Kind: DanmakuSlimeGoopKind.Status };

    /// <summary>团块摊开一会儿以后就只是痕迹，不再判定。</summary>
    internal static bool CanTouch(DanmakuBullet bullet)
    {
        var rt = bullet.SlimeGoopRuntime;
        if (rt == null)
            return false;

        if (rt.Kind == DanmakuSlimeGoopKind.Status || !rt.Landed)
            return true;

        return rt.SplatElapsed < ClumpImpactHitSeconds;
    }

    internal static void TickMotion(DanmakuBullet bullet, float delta, Rect2 bounds)
    {
        var rt = bullet.SlimeGoopRuntime;
        if (rt == null)
            return;

        rt.Elapsed += delta;
        if (!rt.Landed)
        {
            var t = Mathf.Min(rt.Elapsed, rt.FlightSeconds);
            rt.Center = rt.Start + rt.Launch * t + 0.5f * rt.Gravity * t * t;
            rt.Heading = rt.Launch + rt.Gravity * t;
            bullet.RotationRadians = rt.Heading.Angle() - Mathf.Pi * 0.5f;
            if (rt.Elapsed >= rt.FlightSeconds)
                Land(bullet, rt, bounds);
        }
        else
        {
            rt.SplatElapsed += delta;
            rt.Center += rt.SlideVelocity * delta;
            rt.SlideVelocity *= Mathf.Exp(-SlideFriction * delta);
            KeepInside(rt, bullet, bounds);
        }

        bullet.Position = rt.Center - bullet.VisualSize * 0.5f;
    }

    internal static bool TickLifetime(DanmakuBullet bullet)
    {
        var rt = bullet.SlimeGoopRuntime;
        return rt is { Landed: true } && rt.SplatElapsed >= rt.RestSeconds + FadeOutSeconds;
    }

    internal static bool ShouldSplit(DanmakuBullet bullet, Rect2 playableBounds)
    {
        var rt = bullet.SlimeGoopRuntime;
        if (rt is not { SplitNearSoul: true, Landed: false } || bullet.Consumed)
            return false;

        if (rt.Elapsed < rt.FlightSeconds * SplitMinProgress || !playableBounds.HasPoint(rt.Center))
            return false;

        var soul = TryResolveAimField(rt, rt.Center);
        return soul != null && rt.Center.DistanceTo(soul.Value) <= SplitNearSoulPx;
    }

    /// <summary>裂成 3 颗小的，按 120° 往外各自再抛一小段，落地照样摊开。</summary>
    internal static void SpawnSplitPieces(DanmakuBulletField field, DanmakuBullet parent, Rect2 bounds)
    {
        var rt = parent.SlimeGoopRuntime;
        if (rt == null)
            return;

        var rng = new Random(rt.Seed);
        var spin = (float)rng.NextDouble() * Mathf.Tau;
        var scale = parent.VisualSize.Y / BaseSize.Y * SplitPieceScale;
        var pad = BaseSize.X * scale;
        for (var i = 0; i < SplitCount; i++)
        {
            var dir = Vector2.FromAngle(spin + i * Mathf.Tau / SplitCount);
            var distance = Mathf.Lerp(48f, 74f, (float)rng.NextDouble());
            var target = DanmakuSlimeAim.ClampInside(bounds, rt.Center + dir * distance, pad);
            var piece = Create(new DanmakuSlimeShot(
                rt.Center,
                target,
                SplitPieceFlightSeconds,
                SplitPieceGravity,
                scale,
                DanmakuSlimeGoopKind.Status,
                0,
                SplitNearSoul: false,
                rt.AimSoulNetId,
                rt.RestSeconds));
            if (parent.NetworkKey is { } key)
                piece.NetworkKey = key with { Child = (byte)(i + 1) };
            field.Spawn(piece, parent.DamageSource, "slime.split.piece");
        }

        DanmakuCombatSounds.PlaySlimeSplat(0.55f, 1.25f);
    }

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        var rt = bullet.SlimeGoopRuntime;
        if (rt == null)
            return new Rect2(bullet.Position, bullet.HitboxSize);

        if (!rt.Landed)
        {
            var dir = rt.Heading.LengthSquared() > 1f ? rt.Heading.Normalized() : Vector2.Down;
            var head = rt.Center + dir * bullet.VisualSize.Y * 0.22f;
            return new Rect2(head - bullet.HitboxSize * 0.5f, bullet.HitboxSize);
        }

        var puddle = new Vector2(bullet.VisualSize.X, bullet.VisualSize.X) * 0.95f;
        return new Rect2(rt.Center - puddle * 0.5f, puddle);
    }

    internal static bool CanGreenBlock(DanmakuBullet bullet) =>
        bullet.SlimeGoopRuntime is { Landed: false };

    internal static Task ApplySlimedAsync(Creature target) => target.IsDead
        ? Task.CompletedTask
        : CardPileCmd.AddToCombatAndPreview<Slimed>(target, PileType.Discard, 1, null);

    internal static Control CreateVisual(DanmakuBullet data)
    {
        var size = data.VisualSize;
        var root = new Control
        {
            Name = $"Bullet_{TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = size,
            Size = size,
            Position = data.Position,
        };

        var body = new Control
        {
            Name = "Body",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = size,
            PivotOffset = size * 0.5f,
        };
        root.AddChildSafely(body);

        var sprite = CreateSprite(size);
        if (sprite != null)
            body.AddChildSafely(sprite);

        var drops = new Control
        {
            Name = "Drops",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = size,
            Visible = false,
        };
        root.AddChildSafely(drops);
        var texture = LoadTexture();
        for (var i = 0; i < DropCount && texture != null; i++)
        {
            drops.AddChildSafely(new TextureRect
            {
                Name = $"Drop{i}",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
            });
        }

        SyncVisual(root, data);
        return root;
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        node.Position = data.Position;
        var rt = data.SlimeGoopRuntime;
        if (rt == null || node.GetNodeOrNull<Control>("Body") is not { } body)
            return;

        body.Rotation = data.RotationRadians;
        body.Scale = ResolveScale(rt);
        body.Modulate = Colors.White with { A = ResolveAlpha(rt) };
        SyncDrops(node, data, rt);
    }

    private static void Land(DanmakuBullet bullet, DanmakuSlimeGoopRuntime rt, Rect2 bounds)
    {
        rt.Landed = true;
        rt.SplatElapsed = rt.Elapsed - rt.FlightSeconds;
        rt.Center = rt.Target;
        var impact = rt.Heading;
        var carry = rt.Kind == DanmakuSlimeGoopKind.Clump ? ClumpSlideCarry : StatusSlideCarry;
        var slide = impact * carry;
        if (slide.Length() > MaxSlideSpeed)
            slide = slide.Normalized() * MaxSlideSpeed;
        rt.SlideVelocity = slide;
        KeepInside(rt, bullet, bounds);

        var small = bullet.VisualSize.Y < BaseSize.Y * 0.4f;
        if (rt.Kind == DanmakuSlimeGoopKind.Clump)
        {
            DanmakuCombatSounds.PlaySlimeSplat(1f, 0.82f);
            NGame.Instance?.ScreenShake(ShakeStrength.Weak, ShakeDuration.Short, 90f);
        }
        else
        {
            DanmakuCombatSounds.PlaySlimeSplat(small ? 0.35f : 0.6f, small ? 1.3f : 1.05f);
        }
    }

    private static void KeepInside(DanmakuSlimeGoopRuntime rt, DanmakuBullet bullet, Rect2 bounds)
    {
        var half = new Vector2(bullet.VisualSize.X, bullet.VisualSize.X) * 0.5f;
        var clamped = new Vector2(
            Mathf.Clamp(rt.Center.X, bounds.Position.X + half.X, bounds.End.X - half.X),
            Mathf.Clamp(rt.Center.Y, bounds.Position.Y + half.Y, bounds.End.Y - half.Y));
        if (!Mathf.IsEqualApprox(clamped.X, rt.Center.X))
            rt.SlideVelocity = rt.SlideVelocity with { X = 0f };
        if (!Mathf.IsEqualApprox(clamped.Y, rt.Center.Y))
            rt.SlideVelocity = rt.SlideVelocity with { Y = 0f };
        rt.Center = clamped;
    }

    private static Vector2 ResolveScale(DanmakuSlimeGoopRuntime rt)
    {
        if (!rt.Landed)
        {
            var pop = Mathf.Clamp(rt.Elapsed / PopSeconds, 0f, 1f);
            var popScale = Mathf.Lerp(PopStartScale, 1f, EaseOutBack(pop));
            var k = Mathf.Clamp(rt.Heading.Length() / StretchFullSpeed, 0f, 1f);
            var along = 1f + StretchMax * k;
            var across = 1f / Mathf.Sqrt(along) + Mathf.Sin(rt.Elapsed * 19f) * 0.04f;
            return new Vector2(across, along) * popScale;
        }

        var u = rt.SplatElapsed;
        var spring = Mathf.Exp(-SplatSpringDecay * u) * Mathf.Cos(u * SplatSpringHz * Mathf.Tau);
        var shape = PuddleScale + (ImpactScale - PuddleScale) * spring;
        var smear = Mathf.Clamp(rt.SlideVelocity.Length() / 220f, 0f, 1f) * 0.22f;
        shape = new Vector2(shape.X - smear * 0.4f, shape.Y + smear);
        var fadeStart = rt.RestSeconds;
        if (u > fadeStart)
            shape *= Mathf.Lerp(1f, 0.72f, Mathf.Clamp((u - fadeStart) / FadeOutSeconds, 0f, 1f));
        return shape;
    }

    private static float ResolveAlpha(DanmakuSlimeGoopRuntime rt)
    {
        if (!rt.Landed)
            return 1f;

        var stain = rt.Kind == DanmakuSlimeGoopKind.Clump ? ClumpStainAlpha : StatusStainAlpha;
        var u = rt.SplatElapsed;
        var alpha = Mathf.Lerp(1f, stain, Mathf.Clamp(u / StainSettleSeconds, 0f, 1f));
        if (u > rt.RestSeconds)
            alpha *= 1f - Mathf.Clamp((u - rt.RestSeconds) / FadeOutSeconds, 0f, 1f);
        return alpha;
    }

    /// <summary>溅出的几滴：大致顺着落地方向往前、往两边飞，减速、变小、淡掉。只是表现，不判定。</summary>
    private static void SyncDrops(Control node, DanmakuBullet data, DanmakuSlimeGoopRuntime rt)
    {
        if (node.GetNodeOrNull<Control>("Drops") is not { } drops)
            return;

        var u = rt.Landed ? rt.SplatElapsed : -1f;
        if (u < 0f || u > DropLifeSeconds)
        {
            drops.Visible = false;
            return;
        }

        drops.Visible = true;
        var rng = new Random(rt.Seed ^ 0x5bd1);
        var heading = rt.Heading.LengthSquared() > 1f ? rt.Heading.Angle() : Mathf.Pi * 0.5f;
        var center = data.VisualSize * 0.5f;
        var life = u / DropLifeSeconds;
        var dropSize = new Vector2(data.VisualSize.X, data.VisualSize.Y) * 0.26f;
        var count = drops.GetChildCount();
        for (var i = 0; i < count; i++)
        {
            if (drops.GetChild(i) is not TextureRect drop)
                continue;

            var angle = heading + ((float)rng.NextDouble() * 2f - 1f) * 1.35f;
            var speed = Mathf.Lerp(150f, 270f, (float)rng.NextDouble());
            var size = dropSize * Mathf.Lerp(0.6f, 1f, (float)rng.NextDouble()) * (1f - life * 0.55f);
            var travel = speed / DropDecay * (1f - Mathf.Exp(-DropDecay * u));
            var dir = Vector2.FromAngle(angle);
            drop.Size = size;
            drop.PivotOffset = size * 0.5f;
            drop.Position = center + dir * travel - size * 0.5f;
            drop.Rotation = angle - Mathf.Pi * 0.5f;
            drop.Modulate = Colors.White with { A = 1f - life * life };
        }
    }

    private static TextureRect? CreateSprite(Vector2 size)
    {
        if (ResourceLoader.Exists(DanmakuBulletAssets.SlimeBullet)
            && GD.Load<Texture2D>(DanmakuBulletAssets.SlimeBullet) is { } texture)
        {
            return new TextureRect
            {
                Name = "Sprite",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                Size = size,
            };
        }

        // PCK 里还没有 slime.png 时用中叶史莱姆图集里的原版 projectile；图集里它是躺着的，转回竖直。
        if (!ResourceLoader.Exists(DanmakuBulletAssets.LeafSlimeMAtlas)
            || GD.Load<Texture2D>(DanmakuBulletAssets.LeafSlimeMAtlas) is not { } atlas)
            return null;

        var lying = new Vector2(size.Y, size.X);
        return new TextureRect
        {
            Name = "Sprite",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = new AtlasTexture
            {
                Atlas = atlas,
                Region = DanmakuBulletAssets.LeafSlimeMProjectileRegion,
                FilterClip = true,
            },
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = lying,
            PivotOffset = lying * 0.5f,
            Position = (size - lying) * 0.5f,
            Rotation = Mathf.Pi * 0.5f,
        };
    }

    private static Texture2D? LoadTexture()
    {
        if (ResourceLoader.Exists(DanmakuBulletAssets.SlimeBullet))
            return GD.Load<Texture2D>(DanmakuBulletAssets.SlimeBullet);
        return null;
    }

    private static float EaseOutBack(float t)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        var u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }

    private static Vector2? TryResolveAimField(DanmakuSlimeGoopRuntime rt, Vector2 from)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return null;

        if (rt.AimSoulNetId is ulong netId
            && arena.TryGetSoulForNetId(netId) is { ParticipatesInDanmaku: true } aimed
            && GodotObject.IsInstanceValid(aimed.Node))
            return aimed.GetTrailSampleCenter();

        Vector2? nearest = null;
        var best = float.MaxValue;
        foreach (var soul in arena.Souls)
        {
            if (!soul.ParticipatesInDanmaku || !GodotObject.IsInstanceValid(soul.Node))
                continue;

            var pos = soul.GetTrailSampleCenter();
            var d = from.DistanceSquaredTo(pos);
            if (d >= best)
                continue;

            best = d;
            nearest = pos;
        }

        return nearest;
    }
}

internal sealed class DanmakuSlimeGoopRuntime
{
    internal DanmakuSlimeGoopKind Kind { get; init; }

    internal Vector2 Start { get; init; }

    internal Vector2 Target { get; init; }

    internal Vector2 Launch { get; init; }

    internal Vector2 Gravity { get; init; }

    internal float FlightSeconds { get; init; }

    internal float RestSeconds { get; init; }

    internal bool SplitNearSoul { get; init; }

    internal ulong? AimSoulNetId { get; init; }

    internal int Seed { get; init; }

    internal float Elapsed { get; set; }

    internal bool Landed { get; set; }

    internal float SplatElapsed { get; set; }

    internal Vector2 Center { get; set; }

    /// <summary>飞行中是当前速度；落地后保留落地那一刻的速度方向（溅射往哪边）。</summary>
    internal Vector2 Heading { get; set; }

    internal Vector2 SlideVelocity { get; set; }
}
