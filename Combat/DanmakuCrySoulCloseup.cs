using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// id=62 假拼刀的魂特写。尺寸锚仍是开场小框
/// <see cref="Patterns.DanmakuCeremonialBeastPlowPattern.OpeningOuterSize"/>（心 40px + 两条 12px 绿边），
/// 只用来把长按 Z 摆在魂上方，和开场小框同一段空隙。
/// 不画战斗框，也不另放一颗放大的心，不套黄心残影。橙魂保持场上那颗正常大小的心。
/// 场上那块宽橙框由招式在整段特写里关掉（<c>Visible = false</c>），结束再打开。这里不负责那块框。
/// 慢动作和长按 Z 由招式自己做。这里不拦截按键。
/// </summary>
internal sealed class DanmakuCrySoulCloseup
{
    /// <summary>开场小框外沿的一半。Z 提示按这个挂到魂上方，即使特写本身不画框。</summary>
    internal static float FrameHalf =>
        Patterns.DanmakuCeremonialBeastPlowPattern.OpeningOuterSize.X * 0.5f;

    internal static DanmakuCrySoulCloseup Create(Node parent, int zIndex)
    {
        // The close-up used to parent a green OpeningOuterSize frame to the room.
        // Playtest: the orange soul must not sit inside that box. Keep the size only as a prompt anchor.
        _ = parent;
        _ = zIndex;
        return new DanmakuCrySoulCloseup();
    }

    internal void Tick(Vector2 globalCenter, float weight)
    {
        _ = globalCenter;
        _ = weight;
    }

    internal void Free()
    {
    }
}
