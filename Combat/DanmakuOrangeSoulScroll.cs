using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Combat;

/// <summary>
/// 固定弹幕框里的横向滚屏。世界坐标每逻辑帧加上
/// <c>fakecamxspeed = fakecamxspeedbase + fakecamxspeedadditional</c>（基础 -16）。
/// 背景用 <c>spr_battlebg_tiny</c> 平铺，速度线用 <c>spr_pxwhite</c>，对齐控制器 Draw。
/// </summary>
internal static class DanmakuOrangeSoulScroll
{
    private static Control? _root;

    private static Control? _tiles;

    private static Control? _lines;

    private static Control? _obstacles;

    private static int _builtFrame = -1;

    private static Vector2 _builtSize;

    private static float _builtScale;

    internal static void Tick(
        Control interior,
        float cameraPixels,
        float pixelScale,
        int backgroundFrame,
        float lineAlpha,
        float scaleFactor)
    {
        if (!GodotObject.IsInstanceValid(interior))
        {
            Clear();
            return;
        }

        Ensure(interior, backgroundFrame, pixelScale, scaleFactor, lineAlpha);
        if (_tiles != null && GodotObject.IsInstanceValid(_tiles))
        {
            var tile = TileSize(backgroundFrame, pixelScale);
            // cameraPixels 随 fakecamx 变小。取 -camera 的正余数再取负，图向左滚，整格回绕看不出来。
            var shift = tile.X <= 1f ? 0f : -Mathf.PosMod(-cameraPixels, tile.X);
            _tiles.Position = new Vector2(shift, 0f);
        }

        LayoutLines(cameraPixels, pixelScale, lineAlpha);

        if (_obstacles != null && GodotObject.IsInstanceValid(_obstacles))
            _obstacles.Position = new Vector2(cameraPixels, 0f);
    }

    internal static void Clear()
    {
        if (_root != null && GodotObject.IsInstanceValid(_root))
            _root.QueueFree();

        _root = null;
        _tiles = null;
        _lines = null;
        _obstacles = null;
        _builtFrame = -1;
        _builtSize = Vector2.Zero;
    }

    private static void Ensure(Control interior, int frame, float pixelScale, float scaleFactor, float lineAlpha)
    {
        var size = interior.Size;
        var rebuild = _root == null
                      || !GodotObject.IsInstanceValid(_root)
                      || _root.GetParent() != interior
                      || _builtFrame != frame
                      || _builtSize.DistanceSquaredTo(size) > 1f
                      || !Mathf.IsEqualApprox(_builtScale, pixelScale);

        if (!rebuild)
            return;

        Clear();
        var root = new Control
        {
            Name = "OrangeSoulScroll",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ClipContents = true,
            Position = Vector2.Zero,
            Size = size,
            ZIndex = 0,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        interior.AddChildSafely(root);
        interior.MoveChild(root, 0);
        _root = root;

        _tiles = new Control
        {
            Name = "BattleBg",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        root.AddChildSafely(_tiles);
        BuildTiles(frame, size, pixelScale);

        _lines = new Control
        {
            Name = "SpeedLines",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        root.AddChildSafely(_lines);
        BuildLines(size, pixelScale, scaleFactor, lineAlpha);

        _obstacles = new Control
        {
            Name = "ObstacleLayer",
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        root.AddChildSafely(_obstacles);

        _builtFrame = frame;
        _builtSize = size;
        _builtScale = pixelScale;
    }

    private static void BuildTiles(int frame, Vector2 view, float pixelScale)
    {
        if (_tiles == null)
            return;

        var texture = DanmakuOrangeSoulAssets.BattleBg(frame);
        var tile = TileSize(frame, pixelScale);
        if (texture == null || tile.X < 1f || tile.Y < 1f)
            return;

        var cols = Mathf.CeilToInt(view.X / tile.X) + 3;
        var rows = Mathf.CeilToInt(view.Y / tile.Y) + 2;
        for (var y = 0; y < rows; y++)
        {
            for (var x = 0; x < cols; x++)
            {
                var rect = new TextureRect
                {
                    Name = $"Bg_{x}_{y}",
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    Texture = texture,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.Scale,
                    TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                    Position = new Vector2(x * tile.X, y * tile.Y),
                    Size = tile,
                    Modulate = new Color(1f, 1f, 1f, 0.45f),
                };
                _tiles.AddChildSafely(rect);
            }
        }
    }

    private static void BuildLines(Vector2 view, float pixelScale, float scaleFactor, float lineAlpha)
    {
        if (_lines == null)
            return;

        var texture = DanmakuOrangeSoulAssets.Pixel;
        if (texture == null)
            return;

        var spacing = 136f * pixelScale;
        var count = Mathf.Max(3, Mathf.CeilToInt(view.X / Mathf.Max(1f, spacing)) + 2);
        var height = (40f + 177f * scaleFactor) * pixelScale;
        var width = 8f * pixelScale;
        for (var i = 0; i < count; i++)
        {
            var rect = new TextureRect
            {
                Name = $"Line_{i}",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                Size = new Vector2(width, height),
                Modulate = new Color(1f, 1f, 1f, lineAlpha),
            };
            _lines.AddChildSafely(rect);
        }
    }

    private static void LayoutLines(float cameraPixels, float pixelScale, float lineAlpha)
    {
        if (_lines == null || !GodotObject.IsInstanceValid(_lines))
            return;

        var spacing = 136f * pixelScale;
        var screenspace = 680f * pixelScale;
        var count = _lines.GetChildCount();
        if (count == 0 || spacing < 1f)
            return;

        var shift = -Mathf.PosMod(-cameraPixels, spacing);
        for (var i = 0; i < count; i++)
        {
            if (_lines.GetChild(i) is not TextureRect rect)
                continue;

            rect.Position = new Vector2(shift + i * spacing - spacing, 4f * pixelScale);
            var along = Mathf.PosMod(-cameraPixels + 640f * pixelScale + i * spacing, Mathf.Max(1f, screenspace));
            var shade = Mathf.Clamp(along / screenspace, 0.2f, 1f);
            rect.Modulate = new Color(shade, shade, shade, lineAlpha);
        }
    }

    private static Vector2 TileSize(int frame, float pixelScale)
    {
        var texture = DanmakuOrangeSoulAssets.BattleBg(frame);
        if (texture == null)
            return new Vector2(32f, 28f) * pixelScale;

        return texture.GetSize() * pixelScale;
    }
}
