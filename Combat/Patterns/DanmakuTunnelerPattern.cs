using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

internal static class DanmakuTunnelerPattern
{
    internal static DanmakuSoul? PickTarget(DanmakuArena arena, Random random)
    {
        var candidates = arena.Souls
            .Where(soul => soul.ParticipatesInDanmaku && GodotObject.IsInstanceValid(soul.Node))
            .OrderBy(soul => soul.BoundPlayerNetId)
            .ToArray();
        return candidates.Length == 0 ? null : candidates[random.Next(candidates.Length)];
    }

    internal static void ThrowIfAttackerDied(MonsterModel enemy)
    {
        if (!enemy.Creature.IsAlive)
            throw new OperationCanceledException();
    }

    internal static async Task Animate(MonsterModel enemy, float seconds, Action<float>? update = null)
    {
        ThrowIfAttackerDied(enemy);
        update?.Invoke(0f);
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
            ThrowIfAttackerDied(enemy);
            update?.Invoke(Mathf.Min(1f, elapsed / seconds));
        }
    }

    internal static async Task ContactAsync(DanmakuBulletField field, MonsterModel enemy, Rect2 area, int damage,
        float graze, float seconds, bool ellipse, Action<float>? update = null)
    {
        var contact = new DanmakuBullet
        {
            TypeId = "tunneler_bite_contact",
            Position = area.Position,
            Velocity = Vector2.Zero,
            VisualSize = area.Size,
            HitboxSize = area.Size,
            TexturePath = string.Empty,
            Indestructible = true,
            EllipticalHitbox = ellipse,
            Damage = damage,
            GrazePoints = graze,
        };
        field.Spawn(contact, enemy, ellipse ? "tunneler.below.contact" : "tunneler.bite.contact");
        try
        {
            await Animate(enemy, seconds, update);
        }
        finally
        {
            field.RemoveBulletsWhere(bullet => ReferenceEquals(bullet, contact));
        }
    }
}
