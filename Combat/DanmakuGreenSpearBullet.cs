using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// 绿魂测试矛：<c>spear_arrow</c> 默认朝左，沿速度飞向框心；最近威胁换高亮图。
/// </summary>
internal static class DanmakuGreenSpearBullet
{
    internal const string TypeId = "green_spear_arrow";

    internal const float GrazePoints = 3f;

    internal const float NativeWidth = 25f;

    internal const float NativeHeight = 24f;

    internal const float DisplayScale = 2f;

    /// <summary>贴图尖端朝左，旋转需相对 <c>Vector2.Left</c>。</summary>
    private const float SpritePointsLeftRadians = Mathf.Pi;

    internal static Vector2 VisualSize => new(NativeWidth * DisplayScale, NativeHeight * DisplayScale);

    internal static DanmakuBullet Create(Vector2 center, Vector2 travelDir, float speedPxPerSec, int damage)
    {
        var dir = travelDir.LengthSquared() > 0.0001f ? travelDir.Normalized() : Vector2.Left;
        var visual = VisualSize;
        var velocity = dir * speedPxPerSec;
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = center - visual * 0.5f,
            Velocity = velocity,
            VisualSize = visual,
            HitboxSize = new Vector2(visual.X * 0.72f, visual.Y * 0.46f),
            TexturePath = "res://BBT_STR/images/danmaku/soul/green/spear_arrow.png",
            GrazePoints = GrazePoints,
            Indestructible = false,
            Damage = damage,
            RotationRadians = velocity.Angle() - SpritePointsLeftRadians,
            OutOfBoundsFadeSeconds = 8f / 30f,
        };
    }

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

        var texture = DanmakuGreenSoulAssets.SpearArrow;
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
        node.Position = data.Position;
        node.Rotation = data.RotationRadians;
        node.PivotOffset = data.VisualSize * 0.5f;

        if (node.GetNodeOrNull<TextureRect>("Sprite") is not { } sprite)
            return;

        var highlight = IsClosestThreat(data);
        var texture = highlight
            ? DanmakuGreenSoulAssets.SpearArrowHighlight
            : DanmakuGreenSoulAssets.SpearArrow;
        if (texture != null)
            sprite.Texture = texture;
    }

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        var visualCenter = bullet.Position + bullet.VisualSize * 0.5f;
        return new Rect2(visualCenter - bullet.HitboxSize * 0.5f, bullet.HitboxSize);
    }

    private static bool IsClosestThreat(DanmakuBullet self)
    {
        var field = DanmakuArenaHost.Arena?.BulletField;
        if (field == null)
            return false;

        var soulCenter = DanmakuGreenSoulTurn.FindActiveSoul()?.GetHitbox().GetCenter()
                         ?? field.PlayableBounds.GetCenter();

        DanmakuBullet? best = null;
        var bestEta = float.MaxValue;
        field.ForEachUnconsumed(bullet =>
        {
            if (bullet.TypeId != TypeId)
                return;

            var speed = bullet.Velocity.Length();
            if (speed < 1f)
                return;

            var center = bullet.Position + bullet.VisualSize * 0.5f;
            var along = (soulCenter - center).Dot(bullet.Velocity / speed);
            if (along <= 0f)
                return;

            var eta = along / speed;
            if (eta >= bestEta)
                return;

            bestEta = eta;
            best = bullet;
        });

        return best == self;
    }
}
