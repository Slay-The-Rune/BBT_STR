using Godot;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// 让仪式兽站在战斗框顶边正中（id=63/64）。第一次量到立绘时记下身体原点到脚底中点的偏移，之后只按这个偏移跟框顶，
/// 不追每帧动画的轮廓，踩踏动作不会把鹿拽来拽去。框上方放不下时按比例缩小。
/// </summary>
internal sealed class DanmakuCeremonialBeastPerch
{
    /// <summary>脚底压进框边这么多，看起来是踩在框上。</summary>
    private const float SinkPx = 6f;

    /// <summary>缩放时头顶离屏幕顶边至少留这么多。</summary>
    private const float TopMarginPx = 8f;

    private const float MinScale = 0.45f;

    private readonly DanmakuCeremonialBeastRig _rig;

    private readonly DanmakuArena _arena;

    private float _x;

    private float _y;

    private bool _seated;

    private bool _scaled;

    private Vector2 _bias;

    internal DanmakuCeremonialBeastPerch(DanmakuCeremonialBeastRig rig, DanmakuArena arena)
    {
        _rig = rig;
        _arena = arena;
    }

    internal void Tick()
    {
        if (!_rig.IsValid || !GodotObject.IsInstanceValid(_arena.Node))
            return;

        _rig.SustainAboveBox();
        _rig.UpdateShape();
        var frame = _arena.Node.GetGlobalRect();
        if (!_seated)
        {
            if (!TryRect(out var rect))
                return;

            var space = frame.Position.Y - TopMarginPx;
            if (!_scaled && space > 1f && rect.Size.Y > space)
            {
                _scaled = true;
                _rig.SetVisualScale(Mathf.Clamp(space / rect.Size.Y, MinScale, 1f));
                _rig.UpdateShape();
                if (!TryRect(out rect))
                    return;
            }

            _bias = _rig.BodyGlobal - new Vector2(rect.GetCenter().X, rect.End.Y);
            _seated = true;
        }

        var target = new Vector2(frame.GetCenter().X, frame.Position.Y + SinkPx) + _bias;
        var error = target - _rig.BodyGlobal;
        _x += error.X;
        _y += error.Y;
        _rig.Place(_x, _y);
    }

    /// <summary>立绘包围盒和碰撞形状取并。都量不到就等下一帧。</summary>
    private bool TryRect(out Rect2 rect)
    {
        var hasVisual = _rig.TryVisualGlobalRect(out var visual);
        var shape = _rig.Bounds;
        var hasShape = shape.Size.X >= 1f && shape.Size.Y >= 1f;
        if (hasVisual && hasShape)
        {
            rect = visual.Merge(shape);
            return true;
        }

        rect = hasVisual ? visual : shape;
        return hasVisual || hasShape;
    }
}
