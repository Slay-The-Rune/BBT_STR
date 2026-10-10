using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>缩小甲虫「啃食者」：沿灵魂逻辑轨迹行进，碰灵魂造成伤害。</summary>
internal sealed class DanmakuShrinkerEaterProp
{
    internal const float GrazePoints = 1.5f;

    private const float DefaultVisualSize = 48f;

    private const float SpriteRotationOffsetRadians = Mathf.Pi * 0.5f;

    internal Control Node { get; }

    internal DanmakuGrazeTarget GrazeTarget { get; private set; } = null!;

    private readonly TextureRect? _sprite;

    private Vector2 _visualSize;

    private DanmakuShrinkerEaterProp(Control node, TextureRect? sprite)
    {
        Node = node;
        _sprite = sprite;
    }

    internal static DanmakuShrinkerEaterProp Create()
    {
        var visualSize = GetVisualSize();
        var node = new Control
        {
            Name = "ShrinkerEater",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = visualSize,
            Size = visualSize,
            ZIndex = 2,
        };

        node.PivotOffset = visualSize * 0.5f;

        TextureRect? sprite = null;
        if (ResourceLoader.Exists(DanmakuBulletAssets.ShrinkerEater))
        {
            var texture = GD.Load<Texture2D>(DanmakuBulletAssets.ShrinkerEater);
            sprite = new TextureRect
            {
                Name = "Sprite",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Keep,
                Size = visualSize,
                Position = Vector2.Zero,
            };
            node.AddChildSafely(sprite);
        }

        var prop = new DanmakuShrinkerEaterProp(node, sprite)
        {
            _visualSize = visualSize,
        };
        prop.GrazeTarget = new DanmakuGrazeTarget
        {
            GetHitbox = prop.GetHitbox,
            GrazePoints = GrazePoints,
        };
        return prop;
    }

    internal void PlaceAtArenaCenter(Rect2 bounds) =>
        SetPose(bounds.GetCenter(), Vector2.Right);

    internal void SetPose(Vector2 center, Vector2 tangent)
    {
        Node.Position = center - _visualSize * 0.5f;
        Node.Rotation = tangent.Angle() + SpriteRotationOffsetRadians;
        if (_sprite != null)
            _sprite.Rotation = 0f;
    }

    internal Rect2 GetHitbox() => new(Node.Position, _visualSize);

    internal void Dispose()
    {
        if (GodotObject.IsInstanceValid(Node))
            Node.QueueFree();
    }

    private static Vector2 GetVisualSize()
    {
        if (ResourceLoader.Exists(DanmakuBulletAssets.ShrinkerEater))
            return GD.Load<Texture2D>(DanmakuBulletAssets.ShrinkerEater).GetSize();

        return new Vector2(DefaultVisualSize, DefaultVisualSize);
    }
}
