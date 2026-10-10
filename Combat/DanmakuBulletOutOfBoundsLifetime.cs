using Godot;

namespace BBT_STR.Combat;

/// <summary>弹幕离开可玩区后的生命周期处理（按单颗子弹配置）。</summary>
internal static class DanmakuBulletOutOfBoundsLifetime
{
    /// <summary>
    /// 完全离开 <paramref name="playableBounds"/> 后：有渐隐配置则计时，否则立刻可移除。
    /// 返回 <c>true</c> 表示应从弹场移除。
    /// </summary>
    internal static bool Tick(DanmakuBullet bullet, Rect2 playableBounds, float delta)
    {
        if (!IsOutsidePlayableBounds(bullet, playableBounds))
            return false;

        if (bullet.OutOfBoundsFadeSeconds is not float fadeSeconds || fadeSeconds <= 0f)
            return true;

        bullet.FadeOutElapsed ??= 0f;
        bullet.FadeOutElapsed += delta;
        return bullet.FadeOutElapsed >= fadeSeconds;
    }

    internal static float GetAlpha(DanmakuBullet bullet)
    {
        if (bullet.FadeOutElapsed is not float elapsed
            || bullet.OutOfBoundsFadeSeconds is not float fadeSeconds
            || fadeSeconds <= 0f)
            return 1f;

        return 1f - Math.Clamp(elapsed / fadeSeconds, 0f, 1f);
    }

    internal static bool IsOutsidePlayableBounds(DanmakuBullet bullet, Rect2 playableBounds)
    {
        var hitbox = bullet.GetHitbox();
        return hitbox.Position.X + hitbox.Size.X < playableBounds.Position.X
            || hitbox.Position.X > playableBounds.Position.X + playableBounds.Size.X
            || hitbox.Position.Y + hitbox.Size.Y < playableBounds.Position.Y
            || hitbox.Position.Y > playableBounds.Position.Y + playableBounds.Size.Y;
    }
}
