using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// 蛇行扼杀者共用的红蛇皮。藤蔓蹒跚者的藤身是程序线，没有单独的藤贴图；
/// 这里生成一条可平铺的鳞片，乘上红色后给 44 的麻花、45 的双藤和 46 的蛇尾用。
/// 绿色藤蔓不读这些颜色。
/// </summary>
internal static class DanmakuSnakeSkin
{
    /// <summary>亮鳞。乘上灰阶鳞片后仍是红的，不是绿。</summary>
    internal static readonly Color Body = new(0.96f, 0.16f, 0.1f, 1f);

    /// <summary>麻花的另一股，更深，两股才分得开。</summary>
    internal static readonly Color Mate = new(0.48f, 0.05f, 0.06f, 1f);

    /// <summary>腹鳞，尾身一侧的浅色。</summary>
    internal static readonly Color Belly = new(1f, 0.48f, 0.32f, 1f);

    internal static readonly Color Glow = new(0.38f, 0.02f, 0.04f, 0.55f);

    internal static readonly Color Shadow = new(0.07f, 0.01f, 0.02f, 0.9f);

    internal static readonly Color Telegraph = new(1f, 0.38f, 0.28f, 1f);

    internal static readonly Color Flash = new(1f, 0.86f, 0.74f, 1f);

    internal static readonly Color Bud = new(0.55f, 0.05f, 0.06f, 1f);

    internal static readonly Color BudCore = new(1f, 0.58f, 0.4f, 1f);

    internal static readonly Color Debris = new(0.78f, 0.12f, 0.09f, 1f);

    internal static readonly Color DebrisDark = new(0.28f, 0.03f, 0.04f, 1f);

    /// <summary>甩动扫过前，框角上那条淡红弧。</summary>
    internal static readonly Color Arc = new(1f, 0.32f, 0.22f, 1f);

    private static Texture2D? _scales;

    internal static Texture2D Scales
    {
        get
        {
            if (_scales != null && GodotObject.IsInstanceValid(_scales))
                return _scales;

            _scales = ImageTexture.CreateFromImage(BuildScaleImage());
            return _scales;
        }
    }

    /// <summary>
    /// 沿长度平铺的一排叠鳞。右缘盖住左鳞，中间一条浅腹，缝是暗边。
    /// 宽度是周期的整数倍，首尾相接。
    /// </summary>
    private static Image BuildScaleImage()
    {
        const int width = 56;
        const int height = 28;
        const float period = 14f;
        const float radius = 12.5f;
        var cy = (height - 1) * 0.5f;
        var image = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
        var scaleCount = width / (int)period;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var gray = 0.1f;
                var bestK = int.MinValue;
                var bestDx = 0f;
                var bestDy = 0f;
                for (var k = -1; k <= scaleCount + 1; k++)
                {
                    var cx = k * period;
                    var dx = x + 0.5f - cx;
                    var dy = y + 0.5f - cy;
                    if (dx * dx + dy * dy > radius * radius || k <= bestK)
                        continue;

                    bestK = k;
                    bestDx = dx;
                    bestDy = dy;
                }

                if (bestK != int.MinValue)
                {
                    var dist = Mathf.Sqrt(bestDx * bestDx + bestDy * bestDy) / radius;
                    if (dist > 0.88f)
                    {
                        gray = 0.07f;
                    }
                    else
                    {
                        var front = Mathf.Max(0f, bestDx / radius);
                        var belly = Mathf.Clamp(1f - Mathf.Abs(bestDy) / (radius * 0.55f), 0f, 1f);
                        var shineDx = bestDx / radius - 0.25f;
                        var shineDy = bestDy / radius + 0.15f;
                        var shine = Mathf.Clamp(
                            1f - Mathf.Sqrt(shineDx * shineDx + shineDy * shineDy) * 2.4f,
                            0f,
                            1f);
                        gray = 0.34f + 0.18f * belly + 0.16f * front;
                        gray = Mathf.Lerp(gray, 0.98f, shine * 0.8f);
                        gray = Mathf.Clamp(gray, 0.12f, 0.98f);
                    }
                }

                image.SetPixel(x, y, new Color(gray, gray, gray, 1f));
            }
        }

        return image;
    }
}
