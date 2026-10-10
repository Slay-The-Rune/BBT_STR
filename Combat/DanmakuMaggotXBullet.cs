using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat;

/// <summary>
/// 蛆虫 X：命中后吸附灵魂，连续 3 次 1 点伤害（间隔 0.4s），无视灵魂无敌帧；
/// 仅最后一下给灵魂上无敌。多只可同时吸附。吸附时镜像翻转扭动，图层高于灵魂。
/// </summary>
internal static class DanmakuMaggotXBullet
{
    internal const string TypeId = "phrog_maggot_x";

    internal const int TickDamage = 1;

    internal const int HitCount = 3;

    internal const float HitIntervalSeconds = 0.5f;

    internal const float WriggleFlipHSeconds = 0.09f;

    internal const float WriggleFlipVSeconds = 0.14f;

    /// <summary>灵魂在 Interior 内为 2；绝对 Z 需更高才能盖住灵魂。</summary>
    internal const int VisualZIndex = 5;

    internal const float GravityFieldPxPerSecSq = 420f;

    internal const float GrazePointsFlying = 1f;

    internal static string TexturePath(int variant) =>
        variant == 0 ? DanmakuBulletAssets.PhrogMaggot2 : DanmakuBulletAssets.PhrogMaggot3;

    internal static DanmakuBullet Create(Vector2 position, Vector2 burstVelocity, int variant, Vector2 visualSize)
    {
        var spinSign = Random.Shared.Next(2) == 0 ? -1f : 1f;
        var spinDeg = 100f + (float)Random.Shared.NextDouble() * 180f;
        var hitbox = new Vector2(Mathf.Max(visualSize.X, 16f), Mathf.Max(visualSize.Y, 12f));
        var attach = new Vector2(
            (float)(Random.Shared.NextDouble() * 18.0 - 9.0),
            (float)(Random.Shared.NextDouble() * 18.0 - 9.0));
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = position,
            Velocity = Vector2.Zero,
            VisualSize = visualSize,
            HitboxSize = hitbox,
            TexturePath = TexturePath(variant),
            GrazePoints = GrazePointsFlying,
            Indestructible = false,
            Damage = TickDamage,
            OutOfBoundsFadeSeconds = DanmakuMaggotBullet.FadeOutSeconds,
            RotationRadians = (float)Random.Shared.NextDouble() * Mathf.Tau,
            MaggotXRuntime = new DanmakuMaggotXRuntime
            {
                Velocity = burstVelocity,
                AngularVelocityRadians = Mathf.DegToRad(spinDeg) * spinSign,
                AttachOffset = attach,
                FlipHInterval = WriggleFlipHSeconds * (0.75f + (float)Random.Shared.NextDouble() * 0.5f),
                FlipVInterval = WriggleFlipVSeconds * (0.75f + (float)Random.Shared.NextDouble() * 0.5f),
            },
        };
    }

    internal static bool CanGraze(DanmakuBullet bullet) =>
        bullet.MaggotXRuntime is { Phase: MaggotXPhase.Flying };

    internal static void TickMotion(DanmakuBullet bullet, float delta)
    {
        var rt = bullet.MaggotXRuntime;
        if (rt == null || rt.Phase == MaggotXPhase.Attached)
            return;

        rt.Velocity += new Vector2(0f, GravityFieldPxPerSecSq * delta);
        bullet.Position += rt.Velocity * delta;
        bullet.RotationRadians += rt.AngularVelocityRadians * delta;
    }

    internal static void TickAttach(
        DanmakuBullet bullet,
        DanmakuSoul soul,
        Creature target,
        MonsterModel attacker,
        float delta)
    {
        var rt = bullet.MaggotXRuntime;
        if (rt == null || bullet.Consumed)
            return;

        if (rt.Phase == MaggotXPhase.Attached)
        {
            FollowSoul(bullet, soul, rt);
            TickWriggle(rt, delta);
            rt.AttachElapsed += delta;
            TryDealScheduledHits(bullet, rt, target, attacker);
            return;
        }

        if (rt.Phase != MaggotXPhase.Flying)
            return;

        if (!DanmakuBulletCollision.Intersects(bullet, soul.GetHitbox()))
            return;

        rt.Phase = MaggotXPhase.Attached;
        rt.AttachElapsed = 0f;
        rt.HitsDealt = 0;
        rt.FlipHElapsed = 0f;
        rt.FlipVElapsed = 0f;
        bullet.Indestructible = true;
        FollowSoul(bullet, soul, rt);
        TickWriggle(rt, 0f);
        TryDealScheduledHits(bullet, rt, target, attacker);
    }

    internal static bool TickLifetime(DanmakuBullet bullet, Rect2 playableBounds, float delta)
    {
        if (bullet.MaggotXRuntime is { Phase: MaggotXPhase.Attached })
            return false;

        return DanmakuBulletOutOfBoundsLifetime.Tick(bullet, playableBounds, delta);
    }

    internal static Vector2 ResolveVisualSize(int variant) =>
        DanmakuMaggotSurgeBullet.ResolveVisualSize(variant);

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        var rt = data.MaggotXRuntime;
        var flipH = rt?.FlipHorizontal ?? false;
        var flipV = rt?.FlipVertical ?? false;
        node.PivotOffset = data.VisualSize * 0.5f;
        node.Rotation = data.RotationRadians;
        node.Scale = new Vector2(flipH ? -1f : 1f, flipV ? -1f : 1f);
        node.Position = data.Position;
        node.Modulate = Colors.White with { A = DanmakuBulletOutOfBoundsLifetime.GetAlpha(data) };
        node.ZAsRelative = false;
        node.ZIndex = VisualZIndex;
    }

    private static void TickWriggle(DanmakuMaggotXRuntime rt, float delta)
    {
        rt.FlipHElapsed += delta;
        rt.FlipVElapsed += delta;
        if (rt.FlipHElapsed >= rt.FlipHInterval)
        {
            rt.FlipHElapsed = 0f;
            rt.FlipHorizontal = !rt.FlipHorizontal;
        }

        if (rt.FlipVElapsed >= rt.FlipVInterval)
        {
            rt.FlipVElapsed = 0f;
            rt.FlipVertical = !rt.FlipVertical;
        }
    }

    private static void FollowSoul(DanmakuBullet bullet, DanmakuSoul soul, DanmakuMaggotXRuntime rt)
    {
        var center = soul.GetHitbox().GetCenter() + rt.AttachOffset;
        bullet.Position = center - bullet.VisualSize * 0.5f;
    }

    private static void TryDealScheduledHits(
        DanmakuBullet bullet,
        DanmakuMaggotXRuntime rt,
        Creature target,
        MonsterModel attacker)
    {
        if (target.IsDead)
        {
            BeginFall(rt);
            return;
        }

        while (rt.HitsDealt < HitCount && rt.AttachElapsed + 0.0001f >= rt.HitsDealt * HitIntervalSeconds)
        {
            var isLast = rt.HitsDealt == HitCount - 1;
            TaskHelper.RunSafely(
                DanmakuBulletHit.TryApplyHitAsync(
                    target,
                    attacker,
                    TickDamage,
                    ignoreInvulnerability: true));

            if (isLast)
                DanmakuInvulnerability.BeginAfterHit(target);

            rt.HitsDealt++;
            if (isLast)
            {
                bullet.Indestructible = false;
                BeginFall(rt);
                rt.Velocity = new Vector2(rt.AttachOffset.X * 8f, 40f);
                return;
            }
        }
    }

    private static void BeginFall(DanmakuMaggotXRuntime rt)
    {
        if (rt.Phase == MaggotXPhase.Falling)
            return;

        rt.Phase = MaggotXPhase.Falling;
    }
}

internal enum MaggotXPhase
{
    Flying,
    Attached,
    Falling,
}

internal sealed class DanmakuMaggotXRuntime
{
    internal Vector2 Velocity { get; set; }

    internal float AngularVelocityRadians { get; init; }

    internal Vector2 AttachOffset { get; init; }

    internal MaggotXPhase Phase { get; set; }

    internal float AttachElapsed { get; set; }

    internal int HitsDealt { get; set; }

    internal bool FlipHorizontal { get; set; }

    internal bool FlipVertical { get; set; }

    internal float FlipHInterval { get; init; }

    internal float FlipVInterval { get; init; }

    internal float FlipHElapsed { get; set; }

    internal float FlipVElapsed { get; set; }
}
