using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// 把 TP 数字贴图最近邻放大，再把黑边烤进贴图。
/// 字形留白，新长出来的像素是纯黑。染色只乘颜色，黑边保持黑色，和 tplogo 的黑圈一样。
/// </summary>
internal static class TpOutlinedGlyph
{
    /// <summary>和手牌徽章一致：先放大 2 倍，再扩 2px。条上的预览不要再乘一次 UiScale。</summary>
    internal const int Scale = 2;

    internal const int OutlinePx = 2;

    /// <summary>减号源图。数字笔画是 2×2 的美术像素，所以减号高 2、宽 8，垂直居中后和数字中杠对齐。</summary>
    internal static readonly Vector2 MinusSourceSize = new(8f, 2f);

    private const string MinusCacheKey = "bbt_str_tp_minus";

    /// <summary>八方向扩张。</summary>
    private static readonly (int X, int Y)[] OutlineOffsets =
    [
        (-1, -1), (0, -1), (1, -1),
        (-1, 0),           (1, 0),
        (-1, 1),  (0, 1),  (1, 1),
    ];

    private static readonly Dictionary<string, Texture2D> Cache = new();

    internal static Texture2D? FromPath(string path) => FromPath(path, Scale, OutlinePx);

    internal static Texture2D? FromPath(string path, int scale, int outlinePx)
    {
        var key = $"{scale}:{outlinePx}:{path}";
        if (TryGet(key, out var cached))
            return cached;

        if (!ResourceLoader.Exists(path))
            return null;

        var source = GD.Load<Texture2D>(path)?.GetImage();
        return source == null ? null : Store(key, source, scale, outlinePx, path);
    }

    internal static Texture2D? Minus()
    {
        var key = $"{Scale}:{OutlinePx}:{MinusCacheKey}";
        if (TryGet(key, out var cached))
            return cached;

        var width = (int)MinusSourceSize.X;
        var height = (int)MinusSourceSize.Y;
        var image = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
                image.SetPixel(x, y, Colors.White);
        }

        return Store(key, image, Scale, OutlinePx, MinusCacheKey);
    }

    /// <summary>
    /// 先最近邻放大，再按八方向扩 <paramref name="outlinePx"/> 层。
    /// 字形留白，新长出来的像素是纯黑。
    /// </summary>
    internal static Image Compose(Image source, int scale, int outlinePx)
    {
        var src = (Image)source.Duplicate();
        if (src.IsCompressed())
            src.Decompress();

        src.Convert(Image.Format.Rgba8);
        var scaledW = src.GetWidth() * scale;
        var scaledH = src.GetHeight() * scale;
        var width = scaledW + outlinePx * 2;
        var height = scaledH + outlinePx * 2;
        var glyph = new bool[width * height];
        for (var y = 0; y < scaledH; y++)
        {
            var sy = y / scale;
            for (var x = 0; x < scaledW; x++)
            {
                var sx = x / scale;
                if (src.GetPixel(sx, sy).A > 0.5f)
                    glyph[(y + outlinePx) * width + (x + outlinePx)] = true;
            }
        }

        var outlined = (bool[])glyph.Clone();
        for (var step = 0; step < outlinePx; step++)
        {
            var next = (bool[])outlined.Clone();
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    if (!outlined[y * width + x])
                        continue;

                    foreach (var (ox, oy) in OutlineOffsets)
                    {
                        var nx = x + ox;
                        var ny = y + oy;
                        if ((uint)nx >= (uint)width || (uint)ny >= (uint)height)
                            continue;

                        next[ny * width + nx] = true;
                    }
                }
            }

            outlined = next;
        }

        var image = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
        for (var i = 0; i < outlined.Length; i++)
        {
            if (!outlined[i])
                continue;

            image.SetPixel(i % width, i / width, glyph[i] ? Colors.White : Colors.Black);
        }

        return image;
    }

    private static bool TryGet(string key, out Texture2D texture)
    {
        if (Cache.TryGetValue(key, out var found) && found != null && GodotObject.IsInstanceValid(found))
        {
            texture = found;
            return true;
        }

        texture = null!;
        return false;
    }

    private static Texture2D? Store(string key, Image source, int scale, int outlinePx, string label)
    {
        var image = Compose(source, scale, outlinePx);
        if (!HasBakedOutline(image))
        {
            GD.PushError($"BBT_STR TP glyph outline missing for {label}");
            return null;
        }

        var texture = ImageTexture.CreateFromImage(image);
        Cache[key] = texture;
        return texture;
    }

    /// <summary>白字边上必须有黑像素。没有的话说明八方向扩张没写进这张图。</summary>
    private static bool HasBakedOutline(Image image)
    {
        var width = image.GetWidth();
        var height = image.GetHeight();
        var black = 0;
        var whiteTouchingBlack = 0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var pixel = image.GetPixel(x, y);
                if (pixel.A < 0.5f)
                    continue;

                if (pixel.R + pixel.G + pixel.B < 0.2f)
                {
                    black++;
                    continue;
                }

                foreach (var (ox, oy) in OutlineOffsets)
                {
                    var nx = x + ox;
                    var ny = y + oy;
                    if ((uint)nx >= (uint)width || (uint)ny >= (uint)height)
                        continue;

                    var neighbor = image.GetPixel(nx, ny);
                    if (neighbor.A > 0.5f && neighbor.R + neighbor.G + neighbor.B < 0.2f)
                    {
                        whiteTouchingBlack++;
                        break;
                    }
                }
            }
        }

        return black > 0 && whiteTouchingBlack > 0;
    }
}
