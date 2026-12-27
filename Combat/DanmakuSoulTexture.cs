using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// 红魂外观只作用于本机玩家和练习。专用魂图及死亡演出不使用个人配色。
/// </summary>
internal static class DanmakuSoulTexture
{
    /// <summary>描边像素亮度上限（含）；底图描边为纯黑。</summary>
    private const int OutlineLuminanceMax = 16;

    private static readonly Dictionary<string, Image> BaseImageCache = new();

    private static readonly Dictionary<string, Texture2D> TintCache = new();

    private static int _deathRedDepth;

    /// <summary>死亡碎裂演出期间：一律返回未染色红心底图（含碎裂素材）。</summary>
    internal static void BeginDeathRedPresentation() => _deathRedDepth++;

    internal static void EndDeathRedPresentation() =>
        _deathRedDepth = Math.Max(0, _deathRedDepth - 1);

    internal static bool IsDeathRedPresentation => _deathRedDepth > 0;

    internal static Texture2D GetBaseSoulTexture() => GetBaseTexture(DanmakuSoul.TexturePath);

    // A slider can produce hundreds of distinct colors. Keep only the latest custom heart.
    private static string? _customRgb;
    private static Texture2D? _customHeart;

    internal static Texture2D RedSoul(string rgb)
    {
        if (rgb == DanmakuSettingsDto.DefaultRedSoulColor)
            return GetBaseSoulTexture();
        if (_customRgb == rgb && GodotObject.IsInstanceValid(_customHeart))
            return _customHeart!;

        var fill = Color.FromHtml(rgb);
        // On the black battlefield, very dark fills need a visible edge even at full opacity.
        _customHeart = CreateTintedTexture(DanmakuSoul.TexturePath, fill, lightOutline: fill.SrgbToLinear().Luminance < 0.06f);
        _customRgb = rgb;
        return _customHeart;
    }

    internal static Texture2D GetForSoul(bool local)
    {
        if (!SoulSimulation.IsPractice && IsDeathRedPresentation)
            return GetBaseSoulTexture();

        if (!DanmakuSoulColorOverride.TryGetActive(out var soulColor) || soulColor == DanmakuSoulColor.Red)
            return local ? RedSoul(DanmakuInput.GetSettings().RedSoulColor) : GetBaseSoulTexture();

        var heart = soulColor switch
        {
            DanmakuSoulColor.Yellow => DanmakuYellowSoulAssets.HeartFrame(0),
            DanmakuSoulColor.Orange => DanmakuOrangeSoulAssets.HeartWhite(0),
            DanmakuSoulColor.Blue => DanmakuBlueSoulAssets.HeartForDashes(1),
            DanmakuSoulColor.Cyan => DanmakuCyanSoulAssets.HeartForCharges(DanmakuCyanSoulGameplay.Charges),
            DanmakuSoulColor.Green => DanmakuGreenSoulAssets.Heart,
            DanmakuSoulColor.Purple => DanmakuPurpleSoulAssets.Heart,
            _ => null,
        };
        return heart ?? GetTinted(DanmakuSoul.TexturePath, DanmakuSoulColorPalette.GetFill(soulColor));
    }

    internal static Texture2D GetOutline()
    {
        const string path = DanmakuHeartOutlineBurst.TexturePath;
        if ((SoulSimulation.IsPractice || !IsDeathRedPresentation)
            && DanmakuSoulColorOverride.TryGetActive(out var color)
            && color is DanmakuSoulColor.Purple or DanmakuSoulColor.Orange)
            return GetTinted(path, DanmakuSoulColorPalette.GetFill(color));
        return GetBaseTexture(path);
    }

    internal static Texture2D GetBaseTexture(string texturePath)
    {
        if (TintCache.TryGetValue(texturePath, out var cached) && GodotObject.IsInstanceValid(cached))
            return cached;

        var texture = GD.Load<Texture2D>(texturePath);
        TintCache[texturePath] = texture;
        return texture;
    }

    internal static Texture2D GetTinted(string texturePath, Color fillColor)
    {
        var key = $"{texturePath}|{fillColor.ToHtml(false)}";
        if (TintCache.TryGetValue(key, out var cached) && GodotObject.IsInstanceValid(cached))
            return cached;

        var tinted = CreateTintedTexture(texturePath, fillColor);
        TintCache[key] = tinted;
        return tinted;
    }

    private static Image GetBaseImage(string texturePath)
    {
        if (BaseImageCache.TryGetValue(texturePath, out var image))
            return image;

        image = GetBaseTexture(texturePath).GetImage();
        BaseImageCache[texturePath] = image;
        return image;
    }

    private static Texture2D CreateTintedTexture(string texturePath, Color fillColor, bool lightOutline = false)
    {
        var source = GetBaseImage(texturePath);
        using var image = (Image)source.Duplicate();
        var opaqueFill = fillColor with { A = 1f };

        for (var y = 0; y < image.GetHeight(); y++)
        {
            for (var x = 0; x < image.GetWidth(); x++)
            {
                var pixel = image.GetPixel(x, y);
                if (pixel.A <= 0f)
                    continue;

                if (IsOutlinePixel(pixel))
                {
                    if (lightOutline)
                        image.SetPixel(x, y, Colors.White with { A = pixel.A });
                    continue;
                }

                image.SetPixel(x, y, opaqueFill with { A = pixel.A });
            }
        }

        return ImageTexture.CreateFromImage(image);
    }

    private static bool IsOutlinePixel(Color pixel)
    {
        var r = (int)(pixel.R * 255f + 0.5f);
        var g = (int)(pixel.G * 255f + 0.5f);
        var b = (int)(pixel.B * 255f + 0.5f);
        return r + g + b <= OutlineLuminanceMax;
    }
}
