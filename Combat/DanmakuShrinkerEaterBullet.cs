using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat;

/// <summary>啃食甲虫的隐形碰撞体：位置由 pattern 驱动，命中走弹幕 Resolve 队列。</summary>
internal static class DanmakuShrinkerEaterBullet
{
    internal const string TypeId = "shrinker_eater_hit";

    internal static DanmakuBullet Create(Vector2 position, Vector2 hitboxSize, int damage) =>
        new()
        {
            TypeId = TypeId,
            Position = position,
            Velocity = Vector2.Zero,
            VisualSize = hitboxSize,
            HitboxSize = hitboxSize,
            TexturePath = string.Empty,
            GrazePoints = 0f,
            Indestructible = true,
            Damage = damage,
        };
}
