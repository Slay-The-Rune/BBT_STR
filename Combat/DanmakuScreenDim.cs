using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// 盖住整个画面的黑幕。挂在战斗房间下、<c>TopLevel</c>、绝对层级很高：
/// 原版战斗 UI（顶栏、能量、手牌、血条、TP 条）都画在同一个画布里，层级都低于它，所以都会被盖住。
/// 要露在上面的东西（战斗框、心、鹿、按键提示）由调用方抬到更高的绝对层级。
/// 每帧按可见画布区域重新铺满，窗口缩放也不漏边。
/// </summary>
internal sealed class DanmakuScreenDim
{
    private const float BleedPx = 8f;

    private readonly ColorRect _rect;

    private DanmakuScreenDim(ColorRect rect) => _rect = rect;

    internal static DanmakuScreenDim Create(Node parent, int zIndex)
    {
        var rect = new ColorRect
        {
            Name = "DanmakuScreenDim",
            TopLevel = true,
            ZAsRelative = false,
            ZIndex = zIndex,
            Color = new Color(0f, 0f, 0f, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        parent.AddChildSafely(rect);
        var dim = new DanmakuScreenDim(rect);
        dim.Tick(0f);
        return dim;
    }

    internal Node Node => _rect;

    internal void Tick(float alpha)
    {
        if (!GodotObject.IsInstanceValid(_rect))
            return;

        var viewport = _rect.GetViewport();
        if (viewport != null)
        {
            var toCanvas = viewport.GetCanvasTransform().AffineInverse();
            var visible = viewport.GetVisibleRect();
            var a = toCanvas * visible.Position;
            var b = toCanvas * visible.End;
            var topLeft = new Vector2(Mathf.Min(a.X, b.X), Mathf.Min(a.Y, b.Y)) - Vector2.One * BleedPx;
            var size = (b - a).Abs() + Vector2.One * BleedPx * 2f;
            _rect.Position = topLeft;
            _rect.Size = size;
        }

        _rect.Color = new Color(0f, 0f, 0f, Mathf.Clamp(alpha, 0f, 1f));
        _rect.Visible = alpha > 0.001f;
    }

    internal void Free()
    {
        if (GodotObject.IsInstanceValid(_rect))
            _rect.QueueFree();
    }
}