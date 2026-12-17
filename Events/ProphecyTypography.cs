using Godot;

namespace BBT_STR.Events;

// Create local font resources for glass lettering only. The game's event controls keep their own theme.
internal static class ProphecyTypography
{
    private const string Main = "res://BBT_STR/fonts/VonwaonBitmap-16px/VonwaonBitmap-16px.ttf";
    private const string Supplement = "res://BBT_STR/fonts/Unifont/unifont-18.0.02.otf";

    internal static Font Create()
    {
        var primary = PixelFont(Main);
        primary.Fallbacks = [PixelFont(Supplement)];
        return primary;
    }

    private static FontFile PixelFont(string path)
    {
        var source = ResourceLoader.Load<FontFile>(path);
        var font = (FontFile)source.Duplicate();
        font.AllowSystemFallback = false;
        font.Antialiasing = TextServer.FontAntialiasing.None;
        font.Hinting = TextServer.Hinting.None;
        font.SubpixelPositioning = TextServer.SubpixelPositioning.Disabled;
        font.FixedSize = 16;
        font.FixedSizeScaleMode = TextServer.FixedSizeScaleMode.Enabled;
        font.Oversampling = 1;
        return font;
    }
}
