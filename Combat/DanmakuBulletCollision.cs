using Godot;

using MegaCrit.Sts2.Core.Entities.Creatures;

using MegaCrit.Sts2.Core.Models;



namespace BBT_STR.Combat;



/// <summary>弹幕与判定点 AABB 碰撞：消弹优先，再判伤（步骤 10 / 11）。</summary>

internal static class DanmakuBulletCollision

{

    internal static bool Intersects(Rect2 a, Rect2 b) => a.Intersects(b, includeBorders: true);

    internal static bool Intersects(DanmakuBullet bullet, Rect2 soulHitbox)
    {
        if (bullet.VantomLanceZone is { } zone)
            return zone.TouchesDanger(soulHitbox);

        if (bullet.EllipticalHitbox)
            return IntersectsEllipse(bullet.GetHitbox(), soulHitbox);

        if (bullet.SpinyToadSpike is { } spike)
            return spike.Touches(bullet, soulHitbox);

        if (bullet.RubyRaiderRuntime is { FistSpent: true })
            return false;

        if (DanmakuRubyRaiderBullets.TryGetOrientedHitbox(bullet, out var center, out var size, out var rotation))
            return DanmakuRotatedHitbox.IntersectsAabb(center, size, rotation, soulHitbox);

        if (bullet.KnightToothRuntime is { RotateHitbox: true } ink)
            return DanmakuRotatedHitbox.IntersectsAabb(ink.Center, bullet.HitboxSize, bullet.RotationRadians, soulHitbox);

        return Intersects(bullet.GetHitbox(), soulHitbox);
    }

    internal static bool IntersectsEllipse(Rect2 ellipse, Rect2 rect)
    {
        var center = ellipse.GetCenter();
        var closest = center.Clamp(rect.Position, rect.End);
        return ((closest - center) / (ellipse.Size * 0.5f)).LengthSquared() <= 1f;
    }



    internal static void TryResolveHit(

        DanmakuBullet bullet,

        ulong playerNetId,

        Creature target,

        MonsterModel attacker) =>

        DanmakuBulletResolveAction.TryResolveHit(bullet, playerNetId, target, attacker);

}


