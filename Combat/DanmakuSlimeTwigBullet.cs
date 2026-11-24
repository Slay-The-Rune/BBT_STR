using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// 枝中史莱姆戳刺时头上那根被拉长的枝条：沿枝条的斜矩形判定，隐形，画面就是 Spine 本体。
/// 位置每帧由 <c>DanmakuSlimeTacklePattern.RunPokeyAsync</c> 按骨骼写入。
/// </summary>
internal static class DanmakuSlimeTwigBullet
{
    internal const string TypeId = "slime_twig";

    internal const float GrazePoints = 2f;

    internal static DanmakuBullet Create(int damage) =>
        new()
        {
            TypeId = TypeId,
            Position = new Vector2(-100000f, -100000f),
            Velocity = Vector2.Zero,
            VisualSize = Vector2.Zero,
            HitboxSize = Vector2.Zero,
            TexturePath = string.Empty,
            GrazePoints = GrazePoints,
            Indestructible = true,
            Damage = Math.Max(1, damage),
            SlimeTwigRuntime = new DanmakuSlimeTwigRuntime(),
        };

    internal static void SetSegment(DanmakuBullet bullet, Vector2 origin, Vector2 tip, float thickness, bool active)
    {
        var rt = bullet.SlimeTwigRuntime;
        if (rt == null)
            return;

        if (active && !rt.Active)
            bullet.HitPlayerNetIds.Clear();

        rt.Origin = origin;
        rt.Tip = tip;
        rt.Thickness = thickness;
        rt.Active = active && origin.DistanceSquaredTo(tip) > 4f;
        var box = GetHitbox(bullet);
        bullet.Position = box.Position;
        bullet.HitboxSize = box.Size;
    }

    internal static void Deactivate(DanmakuBullet bullet)
    {
        if (bullet.SlimeTwigRuntime is { } rt)
            rt.Active = false;
    }

    internal static bool IsActive(DanmakuBullet bullet) =>
        bullet.SlimeTwigRuntime is { Active: true };

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        if (!TryGetOriented(bullet, out var center, out var size, out var angle))
            return new Rect2(new Vector2(-100000f, -100000f), Vector2.Zero);

        return DanmakuRotatedHitbox.GetEnclosingAabb(center, size, angle);
    }

    internal static bool TouchesSoul(DanmakuBullet bullet, Rect2 soulHitbox) =>
        TryGetOriented(bullet, out var center, out var size, out var angle)
        && DanmakuRotatedHitbox.IntersectsAabb(center, size, angle, soulHitbox);

    internal static bool TouchesGraze(DanmakuBullet bullet, Rect2 maskHitbox) =>
        TouchesSoul(bullet, maskHitbox);

    internal static bool TryGetOriented(DanmakuBullet bullet, out Vector2 center, out Vector2 size, out float angle)
    {
        center = default;
        size = default;
        angle = 0f;
        var rt = bullet.SlimeTwigRuntime;
        if (rt is not { Active: true })
            return false;

        var span = rt.Tip - rt.Origin;
        center = (rt.Origin + rt.Tip) * 0.5f;
        size = new Vector2(span.Length(), rt.Thickness);
        angle = span.Angle();
        return true;
    }

    internal static Control CreateVisual(DanmakuBullet data) =>
        new Control
        {
            Name = $"Bullet_{TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false,
            Position = data.Position,
        };
}

internal sealed class DanmakuSlimeTwigRuntime
{
    internal Vector2 Origin { get; set; }

    internal Vector2 Tip { get; set; }

    internal float Thickness { get; set; }

    internal bool Active { get; set; }
}
