using Godot;

namespace BBT_STR.Combat;

/// <summary>擦弹判定区（grazemask 尺寸，跟随灵魂中心）。</summary>
internal static class DanmakuGraze
{
    internal const float PerFrameDivisor = 30f;

    /// <summary>黄魂平躺：判定矩形随 grazemask 逆时针 90°（非正方形时交换宽高）。</summary>
    private static bool _lyingFlat;

    private static Vector2? _maskSize;

    internal static float FirstEntryTp(float grazePoints) => grazePoints;

    internal static float PerFrameTp(float grazePoints) => grazePoints / PerFrameDivisor;

    internal static void SetLyingFlat(bool lyingFlat) => _lyingFlat = lyingFlat;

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
