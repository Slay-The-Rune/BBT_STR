using Godot;

namespace BBT_STR.Combat;

/// <summary>擦弹判定区（grazemask 尺寸，跟随灵魂中心）。</summary>
internal static class DanmakuGraze
{
    private static Session Data => SoulSimulation.State<Session>();

    private sealed class Session
    {
        /// <summary>黄魂平躺：判定矩形随 grazemask 逆时针 90°（非正方形时交换宽高）。</summary>
        internal bool LyingFlat;
        /// <summary>尖头朝向。0 朝右，π 朝左。这两个角度都是水平，不再交换宽高。</summary>
        internal float TipRadians;
    }

    internal const float PerFrameDivisor = 30f;

    private static Vector2? _maskSize;

    internal static float FirstEntryTp(float grazePoints) => grazePoints;

    internal static float PerFrameTp(float grazePoints) => grazePoints / PerFrameDivisor;

    internal static void SetLyingFlat(bool lyingFlat) => Data.LyingFlat = lyingFlat;

    /// <summary>和橙魂尖头同一帧写上。正方形遮罩在任何角度都不变；非正方形只在尖头接近竖直时才再交换一次。</summary>
    internal static void SetTipRadians(float radians) => Data.TipRadians = radians;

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
        if (size.X < 1f || size.Y < 1f)
            size = new Vector2(24f, 24f);

        if (Data.LyingFlat && !Mathf.IsEqualApprox(size.X, size.Y))
            size = new Vector2(size.Y, size.X);

        // 0 and π are both horizontal. A sign flip must not swap axes or drop the box.
        // Near ±π/2 the long axis turns vertical. A square mask is unchanged either way.
        var along = Mathf.Abs(Mathf.Cos(Data.TipRadians));
        var across = Mathf.Abs(Mathf.Sin(Data.TipRadians));
        if (along + 0.02f < across && !Mathf.IsEqualApprox(size.X, size.Y))
            return new Vector2(Mathf.Max(1f, size.Y), Mathf.Max(1f, size.X));

        return new Vector2(Mathf.Max(1f, size.X), Mathf.Max(1f, size.Y));
    }

    internal static Rect2 GetMaskHitbox(Rect2 soulHitbox)
    {
        var size = GetMaskSize();
        var center = soulHitbox.GetCenter();
        return new Rect2(center - size * 0.5f, size);
    }
}
