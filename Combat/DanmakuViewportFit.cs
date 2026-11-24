using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// 把一个 Control 铺满整个可见画面，不管它挂在什么缩放 / 平移过的父节点下。
/// 原版 Boss / 精英战会缩放战斗场景（<c>NCombatRoom</c>：<c>SceneContainer.Scale = GetCameraScaling()</c>、
/// <c>SceneContainer.Position += GetCameraOffset()</c>，例如仪式兽 0.9 倍、下移 50），
/// 挂在场景容器里按 FullRect 锚定的黑幕就会跟着缩小、偏移，屏幕右边和顶上漏出一截。
/// 这里每次都按视口矩形反算到父节点的本地坐标，缩放、偏移、画布变换都抵掉。
/// </summary>
internal static class DanmakuViewportFit
{
    internal static void Fit(Control control, float bleedPx = 8f)
    {
        if (!GodotObject.IsInstanceValid(control) || !control.IsInsideTree())
            return;

        // 本地坐标 → 屏幕：TopLevel 只受画布变换；否则是父节点的整条变换链加画布。
        var parentToScreen = control.TopLevel || control.GetParent() is not CanvasItem parent
            ? control.GetCanvasTransform()
            : parent.GetGlobalTransformWithCanvas();
        var toLocal = parentToScreen.AffineInverse();
        var screen = control.GetViewportRect().Grow(bleedPx);
        var p0 = toLocal * screen.Position;
        var p1 = toLocal * new Vector2(screen.End.X, screen.Position.Y);
        var p2 = toLocal * screen.End;
        var p3 = toLocal * new Vector2(screen.Position.X, screen.End.Y);
        var min = new Vector2(Mathf.Min(Mathf.Min(p0.X, p1.X), Mathf.Min(p2.X, p3.X)), Mathf.Min(Mathf.Min(p0.Y, p1.Y), Mathf.Min(p2.Y, p3.Y)));
        var max = new Vector2(Mathf.Max(Mathf.Max(p0.X, p1.X), Mathf.Max(p2.X, p3.X)), Mathf.Max(Mathf.Max(p0.Y, p1.Y), Mathf.Max(p2.Y, p3.Y)));
        control.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
        control.Rotation = 0f;
        control.Scale = Vector2.One;
        control.Position = min;
        control.Size = max - min;
    }
}