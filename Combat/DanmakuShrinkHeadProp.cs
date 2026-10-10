using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>缩小甲虫头部装饰：框底居中，可擦弹、无伤害。</summary>
internal sealed class DanmakuShrinkHeadProp
{
    internal const float GrazePoints = 1.5f;

    private const float HeadAnchorYOffsetPx = 6f;

    internal static readonly Vector2 LeftEmitterOffset = new(39f, 84f);

    internal static readonly Vector2 RightEmitterOffset = new(88f, 84f);

    internal Control Node { get; }

    internal DanmakuGrazeTarget GrazeTarget { get; private set; } = null!;

    private Vector2 _visualSize;

    private DanmakuShrinkHeadProp(Control node) => Node = node;

    internal static DanmakuShrinkHeadProp Create()
    {
        var visualSize = GetVisualSize();
        var node = new Control
        {
            Name = "ShrinkerHead",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = visualSize,
            Size = visualSize,
            ZIndex = 0,
        };

        if (ResourceLoader.Exists(DanmakuBulletAssets.ShrinkerHead))
        {
            var texture = GD.Load<Texture2D>(DanmakuBulletAssets.ShrinkerHead);
            node.AddChildSafely(new TextureRect
            {
                Name = "Sprite",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Keep,
                Size = visualSize,
            });
        }

        var prop = new DanmakuShrinkHeadProp(node)
        {
            _visualSize = visualSize,
        };
        prop.GrazeTarget = new DanmakuGrazeTarget
        {
            GetHitbox = prop.GetGrazeHitbox,
            GrazePoints = GrazePoints,
        };
        return prop;
    }

    internal Rect2 GetGrazeHitbox() => new(Node.Position, _visualSize);

    internal void PlaceBelowArena(Rect2 bulletBounds)
    {
        var centerX = bulletBounds.Position.X + bulletBounds.Size.X * 0.5f;
        var topY = bulletBounds.Position.Y + bulletBounds.Size.Y - _visualSize.Y + HeadAnchorYOffsetPx;
        Node.Position = new Vector2(centerX - _visualSize.X * 0.5f, topY);
    }

    internal Vector2 GetEmitterPosition(Vector2 emitterOffset) =>
        Node.Position + emitterOffset;

    internal void Dispose()
    {
        if (GodotObject.IsInstanceValid(Node))
            Node.QueueFree();
    }

    private static Vector2 GetVisualSize()
    {
        if (ResourceLoader.Exists(DanmakuBulletAssets.ShrinkerHead))
            return GD.Load<Texture2D>(DanmakuBulletAssets.ShrinkerHead).GetSize();

        return new Vector2(128f, 128f);
    }
}
