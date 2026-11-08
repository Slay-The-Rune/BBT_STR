using Godot;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace BBT_STR.Combat;

/// <summary>
/// 史莱姆身体判定：隐形碰撞箱，贴 CenterPos / 脚底，不用整块 Bounds。
/// </summary>
internal static class DanmakuSlimeTackleBullet
{
    internal const string TypeId = "slime_tackle_hit";

    internal const float GrazePoints = 2f;

    /// <summary>相对原版 Bounds 宽度；史莱姆本体远小于意图框。</summary>
    internal const float HitboxWidthFromBounds = 0.42f;

    /// <summary>相对 CenterPos 到脚底的距离，包住团块。</summary>
    internal const float HitboxHeightFromCenter = 1.35f;

    internal static DanmakuBullet Create(int damage, NCreatureVisuals visuals) =>
        new()
        {
            TypeId = TypeId,
            Position = Vector2.Zero,
            Velocity = Vector2.Zero,
            VisualSize = Vector2.Zero,
            HitboxSize = Vector2.Zero,
            TexturePath = string.Empty,
            GrazePoints = GrazePoints,
            Indestructible = true,
            Damage = damage,
            SlimeTackleRuntime = new DanmakuSlimeTackleRuntime
            {
                Visuals = visuals,
            },
        };

    internal static Control CreateVisual(DanmakuBullet data) =>
        new ColorRect
        {
            Name = $"Bullet_{TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false,
            Color = new Color(1f, 0.4f, 0.2f, 0f),
            Position = data.Position,
            Size = data.HitboxSize,
        };

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        node.Position = data.Position;
        node.Size = data.HitboxSize;
        node.CustomMinimumSize = data.HitboxSize;
        node.Visible = false;
    }

    internal static bool IsHitActive(DanmakuBullet bullet) =>
        bullet.SlimeTackleRuntime is { HitActive: true };

    internal static Rect2 GetHitbox(DanmakuBullet bullet) =>
        IsHitActive(bullet)
            ? new Rect2(bullet.Position, bullet.HitboxSize)
            : new Rect2(new Vector2(-100000f, -100000f), Vector2.Zero);

    internal static void TickMotion(DanmakuBullet bullet)
    {
        var runtime = bullet.SlimeTackleRuntime;
        if (runtime == null)
            return;

        if (!TryGetBodyFieldRect(runtime.Visuals, out var fieldRect))
        {
            runtime.HitActive = false;
            return;
        }

        bullet.HitboxSize = fieldRect.Size;
        bullet.VisualSize = fieldRect.Size;
        bullet.Position = fieldRect.Position;

        if (runtime.SuppressHit)
        {
            runtime.HitActive = false;
            bullet.HitPlayerNetIds.Clear();
            return;
        }

        var playable = DanmakuArenaHost.Arena?.BulletCoordinateBounds;
        runtime.HitActive = playable is { } bounds
            && bounds.Size.X > 1f
            && bounds.Size.Y > 1f
            && fieldRect.Intersects(bounds, includeBorders: true);

        if (!runtime.HitActive)
        {
            bullet.HitPlayerNetIds.Clear();
            return;
        }

        var now = Time.GetTicksMsec();
        bullet.HitPlayerNetIds.RemoveWhere(id => !DanmakuInvulnerability.IsInvulnerable(id, now));
    }

    internal static Rect2 GetBodyLocalRect(NCreatureVisuals visuals)
    {
        var boundsW = 80f;
        if (visuals.Bounds != null && GodotObject.IsInstanceValid(visuals.Bounds))
            boundsW = Mathf.Max(1f, visuals.Bounds.Size.X);

        var center = visuals.VfxSpawnPosition != null && GodotObject.IsInstanceValid(visuals.VfxSpawnPosition)
            ? visuals.VfxSpawnPosition.Position
            : new Vector2(0f, -boundsW * 0.35f);

        var width = Mathf.Max(24f, boundsW * HitboxWidthFromBounds);
        var height = Mathf.Max(20f, Mathf.Abs(center.Y) * HitboxHeightFromCenter);
        return new Rect2(center.X - width * 0.5f, -height, width, height);
    }

    internal static bool TryGetBodyFieldRect(NCreatureVisuals? visuals, out Rect2 fieldRect)
    {
        fieldRect = default;
        if (visuals == null || !GodotObject.IsInstanceValid(visuals) || !visuals.IsInsideTree())
            return false;

        return TryLocalRectToField(visuals, GetBodyLocalRect(visuals), out fieldRect);
    }

    /// <summary>
    /// 整只立绘在场地里的包围盒（<c>Bounds</c> 控件）。身体判定只有它的一部分，拿判定贴墙会让画出的身子伸进框里。
    /// </summary>
    internal static bool TryGetVisualFieldRect(NCreatureVisuals? visuals, out Rect2 fieldRect)
    {
        fieldRect = default;
        if (visuals == null || !GodotObject.IsInstanceValid(visuals) || !visuals.IsInsideTree())
            return false;

        var bounds = visuals.Bounds;
        if (bounds == null || !GodotObject.IsInstanceValid(bounds))
            return false;

        var size = bounds.Size;
        Rect2 local;
        if (size.X >= 8f && size.Y >= 8f)
        {
            local = new Rect2(bounds.Position, size);
        }
        else
        {
            var width = bounds.OffsetRight - bounds.OffsetLeft;
            var height = bounds.OffsetBottom - bounds.OffsetTop;
            if (width < 8f || height < 8f)
                return false;

            local = new Rect2(bounds.OffsetLeft, bounds.OffsetTop, width, height);
        }

        return TryLocalRectToField(visuals, local, out fieldRect);
    }

    internal static bool TryGetFeetFieldPoint(NCreatureVisuals? visuals, out Vector2 feetField)
    {
        feetField = default;
        if (visuals == null || !GodotObject.IsInstanceValid(visuals) || !visuals.IsInsideTree())
            return false;

        var global = visuals.GetGlobalTransformWithCanvas().Origin;
        var field = DanmakuCoordBridge.TryGlobalToBulletField(global);
        if (field == null)
            return false;

        feetField = field.Value;
        return true;
    }

    internal static bool TryGetBodyCenterFieldPoint(NCreatureVisuals? visuals, out Vector2 centerField)
    {
        centerField = default;
        if (visuals == null || !GodotObject.IsInstanceValid(visuals) || !visuals.IsInsideTree())
            return false;

        var local = visuals.VfxSpawnPosition != null && GodotObject.IsInstanceValid(visuals.VfxSpawnPosition)
            ? visuals.VfxSpawnPosition.Position
            : GetBodyLocalRect(visuals).GetCenter();
        var global = visuals.GetGlobalTransformWithCanvas() * local;
        var field = DanmakuCoordBridge.TryGlobalToBulletField(global);
        if (field == null)
            return false;

        centerField = field.Value;
        return true;
    }

    internal static Vector2 GetBodyCenterLocal(NCreatureVisuals visuals)
    {
        if (visuals.VfxSpawnPosition != null && GodotObject.IsInstanceValid(visuals.VfxSpawnPosition))
            return visuals.VfxSpawnPosition.Position;

        return GetBodyLocalRect(visuals).GetCenter();
    }

    /// <summary>头顶落点：脚底对齐身体判定顶，略沉进团块里。</summary>
    internal static bool TryGetSitFieldPoint(NCreatureVisuals? visuals, out Vector2 sitField)
    {
        sitField = default;
        if (!TryGetBodyFieldRect(visuals, out var rect))
            return false;

        sitField = new Vector2(rect.GetCenter().X, rect.Position.Y + 6f);
        return true;
    }

    private static bool TryLocalRectToField(NCreatureVisuals visuals, Rect2 local, out Rect2 fieldRect)
    {
        fieldRect = default;
        var xf = visuals.GetGlobalTransformWithCanvas();
        var corners = new[]
        {
            local.Position,
            new Vector2(local.End.X, local.Position.Y),
            local.End,
            new Vector2(local.Position.X, local.End.Y),
        };

        float minX = float.PositiveInfinity, minY = float.PositiveInfinity;
        float maxX = float.NegativeInfinity, maxY = float.NegativeInfinity;
        foreach (var corner in corners)
        {
            var field = DanmakuCoordBridge.TryGlobalToBulletField(xf * corner);
            if (field == null)
                return false;

            minX = Mathf.Min(minX, field.Value.X);
            minY = Mathf.Min(minY, field.Value.Y);
            maxX = Mathf.Max(maxX, field.Value.X);
            maxY = Mathf.Max(maxY, field.Value.Y);
        }

        fieldRect = new Rect2(new Vector2(minX, minY), new Vector2(maxX - minX, maxY - minY));
        return fieldRect.Size.X > 1f && fieldRect.Size.Y > 1f;
    }
}

internal sealed class DanmakuSlimeTackleRuntime
{
    internal NCreatureVisuals? Visuals { get; init; }

    internal bool HitActive { get; set; }

    /// <summary>骑乘时关掉碰撞，只保留载体的身体判定。</summary>
    internal bool SuppressHit { get; set; }
}
