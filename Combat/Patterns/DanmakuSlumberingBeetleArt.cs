using Godot;

namespace BBT_STR.Combat.Patterns;

/// <summary>熟睡甲虫图集里的蜷球残影、犁地滚迹和碎土。</summary>
internal static class DanmakuSlumberingBeetleArt
{
    private const string AtlasPath = "res://animations/monsters/slumbering_beetle/slumberingbeetle.png";

    private static bool _ready;
    private static Texture2D? _atlas;
    private static Texture2D? _chunk;
    private static Texture2D? _streak;
    private static Texture2D? _smear0;
    private static Texture2D? _smear1;
    private static Texture2D? _smear2;

    internal static Texture2D? Chunk => _chunk ??= Straight(new Rect2(657, 549, 48, 51));
    internal static Texture2D? Streak => _streak ??= Upright(new Rect2I(108, 231, 32, 737));

    internal static Texture2D? Smear(int index) => index switch
    {
        0 => _smear0 ??= Upright(new Rect2I(142, 543, 424, 425)),
        1 => _smear1 ??= Upright(new Rect2I(165, 170, 411, 371)),
        // The third frame is the only smear packed without a 90° turn.
        _ => _smear2 ??= Straight(new Rect2(815, 620, 307, 348)),
    };

    private static void Ensure()
    {
        if (_ready)
            return;
        _ready = true;
        if (ResourceLoader.Exists(AtlasPath))
            _atlas = GD.Load<Texture2D>(AtlasPath);
    }

    private static Texture2D? Straight(Rect2 region)
    {
        Ensure();
        if (_atlas == null)
            return null;
        return new AtlasTexture { Atlas = _atlas, Region = region, FilterClip = true };
    }

    private static Texture2D? Upright(Rect2I packed)
    {
        Ensure();
        if (_atlas == null)
            return null;

        using var image = _atlas.GetImage();
        if (image == null || image.IsEmpty())
            return null;
        if (packed.Position.X < 0 || packed.Position.Y < 0
            || packed.End.X > image.GetWidth() || packed.End.Y > image.GetHeight())
            return null;

        using var chunk = image.GetRegion(packed);
        chunk.Rotate90(ClockDirection.Clockwise);
        return ImageTexture.CreateFromImage(chunk);
    }

    /// <summary>Only clip ground effects. The rolling actor and its afterimages travel outside the frame.</summary>
    internal sealed class Surface
    {
        internal Polygon2D Mask { get; } = new();
        internal Node2D Paint { get; } = new();
        private Vector2[]? _polygon;

        internal Surface() => Mask.AddChild(Paint);

        internal void Fit(Vector2[]? polygon)
        {
            if (ReferenceEquals(_polygon, polygon))
                return;
            _polygon = polygon;
            Mask.Polygon = polygon ?? [];
            Mask.ClipChildren = polygon is { Length: >= 3 }
                ? CanvasItem.ClipChildrenMode.Only
                : CanvasItem.ClipChildrenMode.Disabled;
        }
    }
}
