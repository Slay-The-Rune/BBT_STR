using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Combat;

/// <summary>
/// 固定弹幕框里的横向滚屏。框内底色保持黑，不铺 <c>spr_battlebg_tiny</c>。
/// 原作控制器 Draw 用 <c>spr_pxwhite</c> 画速度线：间距 136、大约五根铺满 680 宽的画面。
/// 这里按当前框宽均分出同样疏密的灰竖杆，镜头仍用原作的 <c>fakecamx</c>（基础 −16，冲刺再叠加）。
/// </summary>
internal static class DanmakuOrangeSoulScroll
{
    private const float ScriptSpacing = 136f;

    private const int RodsAcross = 5;

    private static Control? _root;

    private static Control? _lines;

    private static Vector2 _builtSize;

    private static float _alpha = 1f;

    private static float _heightScale = 1f;

    /// <summary>灰杆透明度（0～1，1 是平时的样子）和杆高倍率。</summary>
    internal static void SetPresentation(float alpha, float heightScale)
    {
        _alpha = Mathf.Clamp(alpha, 0f, 1f);
        _heightScale = Mathf.Max(0f, heightScale);
        ApplyPresentation();
    }

    internal static void Tick(Control interior, float cameraDr)
    {
        if (!GodotObject.IsInstanceValid(interior))
        {
            Clear();
            return;
        }

        Ensure(interior);
        LayoutLines(cameraDr, interior.Size);
    }

    internal static void Clear()
    {
        FreeRoot();
        _alpha = 1f;
        _heightScale = 1f;
    }

    private static void FreeRoot()
    {
        if (_root != null && GodotObject.IsInstanceValid(_root))
            _root.QueueFree();

        _root = null;
        _lines = null;
        _builtSize = Vector2.Zero;
    }

    private static void Ensure(Control interior)
    {
        var size = interior.Size;
        var rebuild = _root == null
                      || !GodotObject.IsInstanceValid(_root)
                      || _root.GetParent() != interior
                      || _builtSize.DistanceSquaredTo(size) > 1f;

        if (!rebuild)
            return;

        var alpha = _alpha;
        var heightScale = _heightScale;
        FreeRoot();
        _alpha = alpha;
        _heightScale = heightScale;
        var root = new Control
        {
            Name = "OrangeSoulScroll",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ClipContents = true,
            Position = Vector2.Zero,
            Size = size,
            ZIndex = 0,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        interior.AddChildSafely(root);
        interior.MoveChild(root, 0);
        _root = root;

        _lines = new Control
        {
            Name = "SpeedLines",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        root.AddChildSafely(_lines);
        BuildLines(size);
        _builtSize = size;
        ApplyPresentation();
    }

    private static void ApplyPresentation()
    {
        if (_root == null || !GodotObject.IsInstanceValid(_root))
            return;

        _root.Visible = _alpha > 0.01f;
        _root.Modulate = Colors.White with { A = _alpha };
        if (_lines == null || !GodotObject.IsInstanceValid(_lines))
            return;

        var height = Mathf.Max(1f, _root.Size.Y);
        _lines.PivotOffset = new Vector2(0f, height * 0.5f);
        _lines.Position = new Vector2(0f, height * 0.5f);
        _lines.Scale = new Vector2(1f, _heightScale);
    }

    private static void BuildLines(Vector2 view)
    {
        if (_lines == null)
            return;

        var texture = DanmakuOrangeSoulAssets.Pixel;
        if (texture == null)
            return;

        var spacing = Spacing(view.X);
        // 整组最多向左移出将近一格，最右侧还要再留一根，否则每过一格右边会空一截。
        var count = Mathf.CeilToInt(view.X / Mathf.Max(1f, spacing)) + 3;
        var width = RodWidth(view.X);
        for (var i = 0; i < count; i++)
        {
            var rect = new TextureRect
            {
                Name = $"Line_{i}",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                Size = new Vector2(width, Mathf.Max(1f, view.Y)),
                // 脚本是近白再乘 do_lines 0.25，叠在旧格子上会看成暗条。附图里是均匀的中灰。
                Modulate = new Color(0.42f, 0.42f, 0.42f, 1f),
            };
            _lines.AddChildSafely(rect);
        }
    }

    private static void LayoutLines(float cameraDr, Vector2 view)
    {
        if (_lines == null || !GodotObject.IsInstanceValid(_lines))
            return;

        var spacing = Spacing(view.X);
        var count = _lines.GetChildCount();
        if (count == 0 || spacing < 1f)
            return;

        // fakecamx 变小，杆向左走。用 -camera 的正余数，避免负坐标取模把方向弄反。
        var cameraPx = cameraDr * PixelsPerDr(view.X);
        var shift = -Mathf.PosMod(-cameraPx, spacing);
        var width = RodWidth(view.X);
        for (var i = 0; i < count; i++)
        {
            if (_lines.GetChild(i) is not TextureRect rect)
                continue;

            rect.Size = new Vector2(width, Mathf.Max(1f, view.Y));
            rect.Position = new Vector2(shift + i * spacing - spacing, 0f);
        }
    }

    private static float Spacing(float viewWidth) => Mathf.Max(1f, viewWidth / RodsAcross);

    /// <summary>原作每逻辑帧 −16，间距 136。按框宽放大后，一根杆穿过一格的时间和原作一样。</summary>
    private static float PixelsPerDr(float viewWidth) => Spacing(viewWidth) / ScriptSpacing;

    /// <summary>原作 <c>image_xscale = 8</c>。按间距同比放大后，杆宽仍约占一格的 8/136。</summary>
    private static float RodWidth(float viewWidth) => Mathf.Max(2f, 8f * PixelsPerDr(viewWidth));
}
