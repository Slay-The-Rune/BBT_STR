using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// 把战斗场景里「会自己动」的东西整体放慢：所有 SpineSprite 的动画速度、粒子、AnimationPlayer、AnimatedSprite2D。
/// <see cref="Capture"/> 时记下各自原来的速度，<see cref="Apply"/> 按倍率乘上去，<see cref="Restore"/> 原样放回。
/// 排除的子树（战斗框、心、按键提示）不碰，所以心的逻辑和表现照常走。
/// 只管抓取那一刻已经在场的节点；Tween 和着色器里的 TIME 管不到。
/// </summary>
internal sealed class DanmakuWorldSlowMotion
{
    private readonly List<(GodotObject State, float Base)> _spines = new();

    private readonly List<(Node Node, double Base)> _speeds = new();

    private float _scale = 1f;

    private DanmakuWorldSlowMotion()
    {
    }

    internal int Count => _spines.Count + _speeds.Count;

    internal static DanmakuWorldSlowMotion Capture(Node root, params Node?[] exclude)
    {
        var slow = new DanmakuWorldSlowMotion();
        if (GodotObject.IsInstanceValid(root))
            slow.Walk(root, exclude);
        return slow;
    }

    internal void Apply(float scale)
    {
        scale = Mathf.Clamp(scale, 0f, 1f);
        if (Mathf.Abs(scale - _scale) < 0.0005f)
            return;

        _scale = scale;
        foreach (var (state, baseScale) in _spines)
        {
            if (GodotObject.IsInstanceValid(state))
                state.Call("set_time_scale", baseScale * scale);
        }

        foreach (var (node, baseScale) in _speeds)
        {
            if (GodotObject.IsInstanceValid(node))
                node.Set("speed_scale", baseScale * scale);
        }
    }

    internal void Restore()
    {
        Apply(1f);
        _spines.Clear();
        _speeds.Clear();
    }

    private void Walk(Node node, Node?[] exclude)
    {
        foreach (var skip in exclude)
        {
            if (skip != null && skip == node)
                return;
        }

        if (node.IsClass("SpineSprite"))
        {
            if (node.Call("get_animation_state").AsGodotObject() is { } state && GodotObject.IsInstanceValid(state))
                _spines.Add((state, state.Call("get_time_scale").AsSingle()));
        }
        else if (node is GpuParticles2D or CpuParticles2D or AnimationPlayer or AnimatedSprite2D)
        {
            _speeds.Add((node, node.Get("speed_scale").AsDouble()));
        }

        foreach (var child in node.GetChildren())
            Walk(child, exclude);
    }
}