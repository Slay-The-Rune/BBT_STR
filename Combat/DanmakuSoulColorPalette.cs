using Godot;

namespace BBT_STR.Combat;

/// <summary>七色灵魂填充色（描边仍为黑色）。</summary>
internal static class DanmakuSoulColorPalette
{
    /// <summary>红色使用底图原色，不走染色。</summary>
    internal static bool UsesBaseTexture(DanmakuSoulColor color) => color == DanmakuSoulColor.Red;

    internal static Color GetFill(DanmakuSoulColor color) => color switch
    {
        DanmakuSoulColor.Blue => Color.FromHtml("003CFF"),
        DanmakuSoulColor.Green => Color.FromHtml("00A200"),
        DanmakuSoulColor.Cyan => Color.FromHtml("55FFFF"),
        DanmakuSoulColor.Purple => Color.FromHtml("C000FF"),
        DanmakuSoulColor.Orange => Color.FromHtml("FF981D"),
        DanmakuSoulColor.Yellow => Color.FromHtml("FFFF40"),
        _ => Colors.Red,
    };
}
