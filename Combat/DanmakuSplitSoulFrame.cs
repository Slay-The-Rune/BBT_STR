using Godot;

namespace BBT_STR.Combat;

/// <summary>半魂的矩形战斗框，朝向另一框的边可单独做溶解。</summary>
internal sealed class DanmakuSplitSoulFrame
{
    private readonly bool _isLeft;
    private readonly ColorRect _fill = CreateRect(DanmakuArena.FrameInteriorFill);
    private readonly ColorRect _top = CreateRect(DanmakuArena.FrameGreen);
    private readonly ColorRect _bottom = CreateRect(DanmakuArena.FrameGreen);
    private readonly ColorRect _left = CreateRect(DanmakuArena.FrameGreen);
    private readonly ColorRect _right = CreateRect(DanmakuArena.FrameGreen);

    internal Control Node { get; }

    internal ColorRect InnerEdge => _isLeft ? _right : _left;

    internal float BorderWidth { get; private set; }

    internal DanmakuSplitSoulFrame(Control parent, bool isLeft)
    {
        _isLeft = isLeft;
        Node = new Control
        {
            Name = isLeft ? "LeftFrame" : "RightFrame",
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        Node.AddChild(_fill);
        Node.AddChild(_top);
        Node.AddChild(_bottom);
        Node.AddChild(_left);
        Node.AddChild(_right);
        InnerEdge.Name = "InnerEdge";
        parent.AddChild(Node);
    }

    internal void SetRect(Rect2 rect, float borderWidth, float rotation = 0f)
    {
        Node.Position = rect.Position;
        Node.Size = rect.Size;
        Node.PivotOffset = rect.Size * 0.5f;
        Node.Rotation = rotation;
        _fill.Size = rect.Size;

        var width = rect.Size.X;
        var height = rect.Size.Y;
        BorderWidth = Mathf.Min(borderWidth, Mathf.Min(width, height) * 0.5f);
        var border = BorderWidth;
        _top.Size = _bottom.Size = new Vector2(width, border);
        _bottom.Position = new Vector2(0f, height - border);
        _left.Size = _right.Size = new Vector2(border, height - border * 2f);
        _left.Position = new Vector2(0f, border);
        _right.Position = new Vector2(width - border, border);
    }

    internal void GrowInnerEdge(float progress)
    {
        InnerEdge.Visible = progress > 0f;
        InnerEdge.Size = new Vector2(BorderWidth, (Node.Size.Y - BorderWidth * 2f) * progress);
    }

    private static ColorRect CreateRect(Color color) => new()
    {
        Color = color,
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };
}
