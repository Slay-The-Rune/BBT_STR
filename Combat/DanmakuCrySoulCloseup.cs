using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// id=62 假拼刀的魂特写。和仪式兽橙魂开场小框同一套，没有再放大一档：
/// 外沿就是 <see cref="Patterns.DanmakuCeremonialBeastPlowPattern.OpeningOuterSize"/>（心 40px + 两条 12px 绿边），
/// 绿边颜色和宽度跟战斗框开场一致。橙魂仍是场上那颗正常大小的心，这里不另画一颗放大的心，也不套黄心残影。
/// 慢动作和长按 Z 由招式自己做。这里不拦截按键。
/// </summary>
internal sealed class DanmakuCrySoulCloseup
{
    /// <summary>开场小框外沿的一半。Z 提示按这个挂到框顶上方。</summary>
    internal static float FrameHalf =>
        Patterns.DanmakuCeremonialBeastPlowPattern.OpeningOuterSize.X * 0.5f;

    private static float Outer => Patterns.DanmakuCeremonialBeastPlowPattern.OpeningOuterSize.X;

    private static float Border => DanmakuArena.FrameBorderWidth;

    private readonly Node2D _root;

    private DanmakuCrySoulCloseup(Node2D root) => _root = root;

    internal static DanmakuCrySoulCloseup Create(Node parent, int zIndex)
    {
        var root = new Node2D
        {
            Name = "CrySoulCloseup",
            TopLevel = true,
            ZAsRelative = false,
            ZIndex = zIndex,
            Visible = false,
            Scale = Vector2.One,
        };
        parent.AddChildSafely(root);

        var half = FrameHalf;
        var outer = Outer;
        var border = Border;
        AddEdge(root, "Top", new Vector2(-half, -half), new Vector2(outer, border));
        AddEdge(root, "Bottom", new Vector2(-half, half - border), new Vector2(outer, border));
        AddEdge(root, "Left", new Vector2(-half, -half), new Vector2(border, outer));
        AddEdge(root, "Right", new Vector2(half - border, -half), new Vector2(border, outer));
        return new DanmakuCrySoulCloseup(root);
    }

    /// <summary>
    /// 框心跟魂的全局中心走，大小保持开场小框，不随淡入再放大。
    /// 尖头转向由橙魂自己画，框保持轴对齐。
    /// </summary>
    internal void Tick(Vector2 globalCenter, float weight)
    {
        if (!GodotObject.IsInstanceValid(_root))
            return;

        weight = Mathf.Clamp(weight, 0f, 1f);
        _root.Visible = weight > 0.02f;
        if (!_root.Visible)
            return;

        _root.GlobalPosition = globalCenter;
        _root.Scale = Vector2.One;
        _root.Modulate = Colors.White with { A = weight };
    }

    internal void Free()
    {
        if (GodotObject.IsInstanceValid(_root))
            _root.QueueFree();
    }

    private static void AddEdge(Node parent, string name, Vector2 position, Vector2 size)
    {
        parent.AddChild(new ColorRect
        {
            Name = name,
            Position = position,
            Size = size,
            Color = DanmakuArena.FrameGreen,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 1,
        });
    }
}
