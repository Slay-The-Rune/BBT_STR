using Godot;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Characters;

namespace BBT_STR.Combat;

/// <summary>
/// 灵魂 / 碎裂素材染色：仅替换红色填充，保留 1px 黑色描边与透明区域。
/// 战士（<see cref="Ironclad"/>）使用未染色的默认底图。
/// 黄/蓝/青专用魂图仅用于默认魂贴图路径；死亡演出强制红底。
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

    internal static Texture2D GetForPlayer(Player? player) =>
        GetForPlayer(player, DanmakuSoul.TexturePath);

    internal static Texture2D GetForPlayer(Player? player, string texturePath)
    {
        if (!ResourceLoader.Exists(texturePath))
            return GetBaseTexture(texturePath);

        // 死亡演出：魂本体与碎裂素材统一红色底图
        if (IsDeathRedPresentation)
            return GetBaseTexture(texturePath);

        if (DanmakuSoulColorOverride.TryGetActive(out var soulColor)
            && texturePath == DanmakuSoul.TexturePath)
        {
            if (soulColor == DanmakuSoulColor.Yellow)
            {
                var yellow = DanmakuYellowSoulAssets.HeartFrame(0);
                if (yellow != null)
                    return yellow;
            }

            if (soulColor == DanmakuSoulColor.Blue)
            {
                var blue = DanmakuBlueSoulAssets.HeartForDashes(1);
                if (blue != null)
                    return blue;
            }

            if (soulColor == DanmakuSoulColor.Cyan)
            {
                var cyan = DanmakuCyanSoulAssets.HeartForCharges(DanmakuCyanSoulGameplay.Charges);
                if (cyan != null)
                    return cyan;
            }

            if (soulColor == DanmakuSoulColor.Green)
            {
                var green = DanmakuGreenSoulAssets.Heart;
                if (green != null)
                    return green;
            }

            if (soulColor == DanmakuSoulColor.Purple)
            {
                var purple = DanmakuPurpleSoulAssets.Heart;
                if (purple != null)
                    return purple;
            }

            if (soulColor == DanmakuSoulColor.Orange)
            {
                var orange = DanmakuOrangeSoulAssets.HeartFrame(0);
                if (orange != null)
                    return orange;
            }

            if (DanmakuSoulColorPalette.UsesBaseTexture(soulColor))
                return GetBaseTexture(texturePath);

            return GetTinted(texturePath, DanmakuSoulColorPalette.GetFill(soulColor));
        }

        if (DanmakuSoulColorOverride.TryGetActive(out soulColor)
            && !DanmakuSoulColorPalette.UsesBaseTexture(soulColor)
            && soulColor is not (DanmakuSoulColor.Yellow or DanmakuSoulColor.Blue or DanmakuSoulColor.Cyan or DanmakuSoulColor.Green or DanmakuSoulColor.Orange))
        {
            // 紫等染色魂：碎裂素材也按填充色染色。橙魂有专用贴图，死亡演出走红底。
            return GetTinted(texturePath, DanmakuSoulColorPalette.GetFill(soulColor));
        }

        if (player == null || player.Character is Ironclad)
            return GetBaseTexture(texturePath);

        return GetTinted(texturePath, player.Character.MapDrawingColor);
    }

    private static Texture2D GetBaseTexture(string texturePath)
    {
        if (TintCache.TryGetValue(texturePath, out var cached) && GodotObject.IsInstanceValid(cached))
            return cached;

        var texture = GD.Load<Texture2D>(texturePath);
        TintCache[texturePath] = texture;
        return texture;
    }

    private static Texture2D GetTinted(string texturePath, Color fillColor)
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

    private static Texture2D CreateTintedTexture(string texturePath, Color fillColor)
    {
        var source = GetBaseImage(texturePath);
        var image = (Image)source.Duplicate();
        var opaqueFill = fillColor with { A = 1f };

        for (var y = 0; y < image.GetHeight(); y++)
        {
            for (var x = 0; x < image.GetWidth(); x++)
            {
                var pixel = image.GetPixel(x, y);
                if (pixel.A <= 0f)
                    continue;

                if (IsOutlinePixel(pixel))
                    continue;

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
