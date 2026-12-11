using Godot;

namespace BBT_STR.Combat;

/// <summary>紫魂贴图。心在 PCK 的 purple 目录，横轨背景使用两张平铺贴图。</summary>
internal static class DanmakuPurpleSoulAssets
{
    private const int ArrowFrameCount = 2;

    private const string Root = "res://BBT_STR/images/danmaku/soul/purple";

    private const string ArrowResRoot = "res://BBT_STR/images/danmaku/vfx/pinkarrows/spr_pinkarrows_";

    private const string ArrowEmbeddedRoot = "BBT_STR/images/danmaku/vfx/pinkarrows/spr_pinkarrows_";

    private static readonly byte[]?[] ArrowRgba = new byte[]?[ArrowFrameCount];

    private static readonly bool[] ArrowTried = new bool[ArrowFrameCount];

    private static Texture2D? _heart;

    internal static int ArrowWidth { get; private set; } = 32;

    internal static int ArrowHeight { get; private set; } = 32;

    internal static Texture2D? Heart => _heart ??= Load($"{Root}/purpleheart.png");

    internal static byte[]? ArrowPixels(int frame)
    {
        if (ArrowTried[frame])
            return ArrowRgba[frame];

        ArrowTried[frame] = true;
        using var image = LoadArrowImage(frame);
        if (image == null)
            return null;

        ArrowWidth = image.GetWidth();
        ArrowHeight = image.GetHeight();
        return ArrowRgba[frame] = image.GetData();
    }

    private static Image? LoadArrowImage(int frame)
    {
        var path = $"{ArrowResRoot}{frame}.png";
        if (ResourceLoader.Exists(path))
        {
            var imported = GD.Load<Texture2D>(path);
            var image = imported?.GetImage();
            if (image != null && image.GetWidth() > 0)
            {
                if (image.GetFormat() != Image.Format.Rgba8)
                    image.Convert(Image.Format.Rgba8);

                return image;
            }
        }

        using var stream = typeof(DanmakuPurpleSoulAssets).Assembly.GetManifestResourceStream($"{ArrowEmbeddedRoot}{frame}.png");
        if (stream == null)
            return null;

        var bytes = new byte[stream.Length];
        var read = 0;
        while (read < bytes.Length)
        {
            var n = stream.Read(bytes, read, bytes.Length - read);
            if (n <= 0)
                break;

            read += n;
        }

        var embedded = new Image();
        if (embedded.LoadPngFromBuffer(bytes) != Error.Ok)
        {
            embedded.Dispose();
            return null;
        }

        return embedded;
    }

    private static Texture2D? Load(string path)
    {
        if (!ResourceLoader.Exists(path))
            return null;

        return GD.Load<Texture2D>(path);
    }
}
