using Godot;

namespace BBT_STR.Combat.Patterns;

/// <summary>Spine 写出的是转向前的宽高和左下角裁剪偏移。转回后再复原画布。</summary>
internal static class DanmakuMyteSprites
{
    private const string AtlasPath = "res://animations/monsters/myte/myte.png";
    private static readonly Lazy<Image?> Atlas = new(ReadAtlas);
    private static readonly Texture2D?[] Goo = new Texture2D?[8];
    private static Texture2D? _projectile, _mine, _drop, _wind, _ring, _pincer, _body;
    internal static Texture2D Projectile => _projectile ??= Bake(new(265, 457, 92, 94, true));
    internal static Texture2D Mine => _mine ??= Bake(new(265, 457, 92, 94, true), red: true);
    internal static Texture2D Drop => _drop ??= Bake(new(530, 318, 37, 15));
    internal static Texture2D Wind => _wind ??= Bake(new(557, 677, 257, 5, true));
    internal static Texture2D Ring => _ring ??= Bake(new(395, 129, 99, 97));
    internal static Texture2D Pincer => _pincer ??= Bake(new(274, 797, 62, 90, true));
    internal static Texture2D Body => _body ??= Bake(new(366, 811, 212, 189, true));

    internal static Texture2D GooFrame(int frame)
    {
        frame = Mathf.Clamp(frame, 0, 7);
        return Goo[frame] ??= Bake(GooRegions[frame], canvas: true);
    }

    private static readonly Region[] GooRegions =
    [
        new(395, 24, 47, 51, false, 174, 129),
        new(265, 356, 99, 93, true, 151, 109),
        new(360, 228, 161, 168, true, 89, 72),
        new(366, 627, 182, 189, true, 74, 64),
        new(2, 233, 212, 236, true, 55, 33),
        new(148, 6, 220, 245, true, 47, 28),
        new(2, 447, 234, 261, true, 37, 20),
        new(2, 683, 243, 270, true, 31, 15),
    ];

    private readonly record struct Region(int X, int Y, int W, int H, bool Rotated = false, int Ox = 0, int Oy = 0);

    private static Image? ReadAtlas()
    {
        var atlas = GD.Load<Texture2D>(AtlasPath)?.GetImage();
        if (atlas == null || atlas.IsEmpty() || (atlas.IsCompressed() && atlas.Decompress() != Error.Ok))
        {
            MainFile.Logger.Warn("无法读取异螨图集，改用轮廓提示。");
            return null;
        }

        if (atlas.GetFormat() != Image.Format.Rgba8)
            atlas.Convert(Image.Format.Rgba8);
        return atlas;
    }

    private static Texture2D Bake(Region region, bool canvas = false, bool red = false)
    {
        var width = region.Rotated ? region.H : region.W;
        var height = region.Rotated ? region.W : region.H;
        if (Atlas.Value is not { } atlas || region.X + width > atlas.GetWidth() || region.Y + height > atlas.GetHeight())
            return Fallback(canvas ? 327 : region.W, canvas ? 327 : region.H);

        using var chunk = atlas.GetRegion(new Rect2I(region.X, region.Y, width, height));
        if (region.Rotated)
            chunk.Rotate90(ClockDirection.Clockwise);
        if (red)
        {
            // Keep the native droplet's alpha, bright rim and uneven soft interior.
            for (var y = 0; y < chunk.GetHeight(); y++)
            for (var x = 0; x < chunk.GetWidth(); x++)
            {
                var c = chunk.GetPixel(x, y);
                chunk.SetPixel(x, y, new Color(c.G, c.B + 0.07f, c.R * 0.50f, c.A));
            }
        }
        if (!canvas)
            return ImageTexture.CreateFromImage(chunk);

        using var sheet = Image.CreateEmpty(327, 327, false, Image.Format.Rgba8);
        sheet.Fill(Colors.Transparent);
        sheet.BlitRect(chunk, new Rect2I(0, 0, region.W, region.H), new(region.Ox, 327 - region.Oy - region.H));
        return ImageTexture.CreateFromImage(sheet);
    }

    private static Texture2D Fallback(int width, int height)
    {
        using var image = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
        var center = new Vector2(width, height) * 0.5f;
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var radius = ((new Vector2(x, y) - center) / center).Length();
            if (radius < 1f)
                image.SetPixel(x, y, radius > 0.85f ? Colors.White : new Color(0.65f, 0.97f, 0.18f, 0.65f));
        }
        return ImageTexture.CreateFromImage(image);
    }
}
