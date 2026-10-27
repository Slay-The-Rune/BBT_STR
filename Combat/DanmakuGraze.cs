using Godot;

namespace BBT_STR.Combat;

/// <summary>擦弹判定区（grazemask 尺寸，跟随灵魂中心）。</summary>
internal static class DanmakuGraze
{
    internal const float PerFrameDivisor = 30f;

    /// <summary>黄魂平躺：判定矩形随 grazemask 逆时针 90°（非正方形时交换宽高）。</summary>
    private static bool _lyingFlat;

    /// <summary>尖头朝向。0 朝右，π 朝左。这两个角度都是水平，不再交换宽高。</summary>
    private static float _tipRadians;

    private static Vector2? _maskSize;

    internal static float FirstEntryTp(float grazePoints) => grazePoints;

    internal static float PerFrameTp(float grazePoints) => grazePoints / PerFrameDivisor;

    internal static void SetLyingFlat(bool lyingFlat) => _lyingFlat = lyingFlat;

    /// <summary>和橙魂尖头同一帧写上。正方形遮罩在任何角度都不变；非正方形只在尖头接近竖直时才再交换一次。</summary>
    internal static void SetTipRadians(float radians) => _tipRadians = radians;

    internal static Vector2 GetMaskSize()
    {
        if (!_maskSize.HasValue)
        {
            if (ResourceLoader.Exists(DanmakuGrazeAssets.GrazeMask))
                _maskSize = GD.Load<Texture2D>(DanmakuGrazeAssets.GrazeMask).GetSize();
            else
                _maskSize = new Vector2(24f, 24f);
        }

        var size = _maskSize.Value;
        if (_lyingFlat && !Mathf.IsEqualApprox(size.X, size.Y))
            size = new Vector2(size.Y, size.X);

        // 0 和 π：|cos| ≥ |sin|，长轴留在水平方向，180° 不会把擦弹盒翻反。
        // 接近 ±π/2 才把长轴转到竖直。正方形两次交换都是原样。
        if (Mathf.Abs(Mathf.Cos(_tipRadians)) < Mathf.Abs(Mathf.Sin(_tipRadians))
            && !Mathf.IsEqualApprox(size.X, size.Y))
            return new Vector2(size.Y, size.X);

        return size;
    }

    internal static Rect2 GetMaskHitbox(Rect2 soulHitbox)
    {
        var size = GetMaskSize();
        var center = soulHitbox.GetCenter();
        return new Rect2(center - size * 0.5f, size);
    }
}
