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
    private static Session Data => SoulSimulation.State<Session>();

    private sealed class Session
    {
        internal Control? Root;
        internal Control? Lines;
        internal Vector2 BuiltSize;
        internal float Alpha = 1f;
        /// <summary>
        /// 把滚屏钉在长条战斗框的内底上。假拼刀会把魂挂到框外；不钉的话下一帧
        /// <see cref="Tick"/> 会跟着魂的新父节点重建，竖杆变成另一块包住魂的宽内底。
        /// 长条本身要留着，所以这里只换父节点，不把杆藏掉。
        /// </summary>
        internal Control? PinnedHost;
        /// <summary>
        /// 灰速度杆（整条滚屏）是否被藏掉。跟特写无关：不移动魂，也不改战斗框。
        /// 旧路径会把杆藏掉；假拼刀要留着长条框，收招时把这里清回 false。
        /// </summary>
        internal bool GrayRodSuppressed;
        /// <summary>
        /// 开场时的镜头位置（DR 单位）。杆只有开场后从右边界外被滚屏带进来的才画，框从右往左铺满，
        /// 速度就是正常滚屏，不会突然冒出来。null = 下一次 Tick 记下。
        /// </summary>
        internal float? EntryCameraDr;
        internal bool EntryDone;
    }

    private const float ScriptSpacing = 136f;

    private const int RodsAcross = 5;

    /// <summary>灰杆整体透明度（仪式兽框拉开后淡入用），默认 1。</summary>
    internal static float Alpha { get => Data.Alpha; set => Data.Alpha = value; }

    internal static void SetPinnedHost(Control? host)
    {
        Data.PinnedHost = host != null && GodotObject.IsInstanceValid(host) ? host : null;
    }

    /// <summary>压制或放开灰速度杆。不是特写开关。</summary>
    internal static void SetGrayRodSuppressed(bool suppressed)
    {
        Data.GrayRodSuppressed = suppressed;
        if (suppressed && Data.Root != null && GodotObject.IsInstanceValid(Data.Root))
            Data.Root.Visible = false;
    }

    internal static void Tick(Control interior, float cameraDr)
    {
        if (Data.PinnedHost != null)
        {
            if (GodotObject.IsInstanceValid(Data.PinnedHost))
                interior = Data.PinnedHost;
            else
                Data.PinnedHost = null;
        }

        if (!GodotObject.IsInstanceValid(interior))
        {
            Clear();
            return;
        }

        Ensure(interior);
        if (Data.Root != null && GodotObject.IsInstanceValid(Data.Root))
            Data.Root.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(Alpha, 0f, 1f));
        LayoutLines(cameraDr, interior.Size);
        if (Data.Root != null && GodotObject.IsInstanceValid(Data.Root))
            Data.Root.Visible = !Data.GrayRodSuppressed;
    }

    internal static void Clear()
    {
        Data.GrayRodSuppressed = false;
        Data.PinnedHost = null;
        DestroyNodes();
        Restart();
    }

    /// <summary>重新从右边铺进来（仪式兽框拉成扁框后用）。</summary>
    internal static void Restart()
    {
        Data.EntryCameraDr = null;
        Data.EntryDone = false;
    }

    private static void DestroyNodes()
    {
        if (Data.Root != null && GodotObject.IsInstanceValid(Data.Root))
            Data.Root.QueueFree();

        Data.Root = null;
        Data.Lines = null;
        Data.BuiltSize = Vector2.Zero;
    }

    private static void Ensure(Control interior)
    {
        var size = interior.Size;
        var rebuild = Data.Root == null
                      || !GodotObject.IsInstanceValid(Data.Root)
                      || Data.Root.GetParent() != interior
                      || Data.BuiltSize.DistanceSquaredTo(size) > 1f;

        if (!rebuild)
            return;

        DestroyNodes();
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
        Data.Root = root;

        Data.Lines = new Control
        {
            Name = "SpeedLines",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        root.AddChildSafely(Data.Lines);
        BuildLines(size);
        Data.BuiltSize = size;
    }

    private static void BuildLines(Vector2 view)
    {
        if (Data.Lines == null)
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
            Data.Lines.AddChildSafely(rect);
        }
    }

    private static void LayoutLines(float cameraDr, Vector2 view)
    {
        if (Data.Lines == null || !GodotObject.IsInstanceValid(Data.Lines))
            return;

        var spacing = Spacing(view.X);
        var count = Data.Lines.GetChildCount();
        if (count == 0 || spacing < 1f)
            return;

        // fakecamx 变小，杆向左走。用 -camera 的正余数，避免负坐标取模把方向弄反。
        var cameraPx = cameraDr * PixelsPerDr(view.X);
        var shift = -Mathf.PosMod(-cameraPx, spacing);
        var width = RodWidth(view.X);
        // 进场前沿：开场时在右边界，之后和杆同速往左。前沿左边的杆开场时就在框里，不画；右边的是滚进来的。
        Data.EntryCameraDr ??= cameraDr;
        var front = Data.EntryDone ? float.MinValue : view.X - (Data.EntryCameraDr.Value - cameraDr) * PixelsPerDr(view.X);
        if (front < -spacing * 2f)
            Data.EntryDone = true;

        for (var i = 0; i < count; i++)
        {
            if (Data.Lines.GetChild(i) is not TextureRect rect)
                continue;

            var x = shift + i * spacing - spacing;
            rect.Size = new Vector2(width, Mathf.Max(1f, view.Y));
            rect.Position = new Vector2(x, 0f);
            rect.Visible = Data.EntryDone || x >= front - 0.5f;
        }
    }

    private static float Spacing(float viewWidth) => Mathf.Max(1f, viewWidth / RodsAcross);

    /// <summary>原作每逻辑帧 −16，间距 136。按框宽放大后，一根杆穿过一格的时间和原作一样。</summary>
    private static float PixelsPerDr(float viewWidth) => Spacing(viewWidth) / ScriptSpacing;

    /// <summary>原作 <c>image_xscale = 8</c>。按间距同比放大后，杆宽仍约占一格的 8/136。</summary>
    private static float RodWidth(float viewWidth) => Mathf.Max(2f, 8f * PixelsPerDr(viewWidth));
}
