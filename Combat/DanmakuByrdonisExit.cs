using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// 战斗框一侧的出口。缺口处蓝魂不再把框壁当墙，全员离开后由 pattern 结束回合。
/// </summary>
internal static class DanmakuByrdonisExit
{
    internal enum Edge
    {
        Left,
        Right,
        Top,
        Bottom,
    }

    private const float BeyondPx = 6f;

    private const float MouthReleasePx = 28f;

    private static readonly HashSet<ulong> Exited = [];

    private static bool _open;

    private static Edge _edge;

    private static float _along0;

    private static float _along1;

    private static float _pocket;

    private static Rect2 _interior;

    private static Control? _border;

    private static Control? _hiddenEdge;

    internal static bool IsOpen => _open;

    internal static void Open(DanmakuArena arena, Edge edge, float along0, float along1, float pocket)
    {
        ForceClose();
        if (!GodotObject.IsInstanceValid(arena.Node) || !GodotObject.IsInstanceValid(arena.Interior))
            return;

        if (along1 < along0)
            (along0, along1) = (along1, along0);

        _open = true;
        _edge = edge;
        _along0 = along0;
        _along1 = along1;
        _pocket = Mathf.Max(16f, pocket);
        _interior = new Rect2(Vector2.Zero, arena.Interior.Size);
        Exited.Clear();
        ApplyGap(arena);
    }

    internal static void ForceClose()
    {
        if (_border != null && GodotObject.IsInstanceValid(_border))
        {
            var doomed = new List<Node>();
            foreach (var child in _border.GetChildren())
            {
                if (child.Name.ToString().StartsWith("ByrdonisExitGap", StringComparison.Ordinal))
                    doomed.Add(child);
            }

            foreach (var node in doomed)
                node.QueueFree();

            if (_hiddenEdge != null && GodotObject.IsInstanceValid(_hiddenEdge))
            {
                _hiddenEdge.Visible = true;
                FitFullEdge(_hiddenEdge, _edge, _border.Size);
            }
        }

        _open = false;
        _border = null;
        _hiddenEdge = null;
        Exited.Clear();
    }

    internal static void MarkExited(ulong netId) => Exited.Add(netId);

    internal static bool Blocks(DanmakuSoul soul) =>
        _open && soul.BoundPlayerNetId is ulong netId && Exited.Contains(netId);

    internal static bool TryMarkOutside(DanmakuSoul soul)
    {
        if (!_open || soul.BoundPlayerNetId is not ulong netId)
            return false;

        if (Exited.Contains(netId) || !IsBeyond(soul))
            return false;

        Exited.Add(netId);
        DanmakuByrdonisSession.BroadcastExit(netId);
        return true;
    }

    internal static bool AllLivingExited(DanmakuArena arena)
    {
        if (!_open)
            return false;

        var state = CombatManager.Instance?.DebugOnlyGetState();
        if (state == null)
            return false;

        var any = false;
        foreach (var player in state.Players)
        {
            if (player.Creature is not { IsDead: false })
                continue;

            var soul = arena.TryGetSoulForPlayer(player);
            if (soul == null || !GodotObject.IsInstanceValid(soul.Node))
                continue;

            any = true;
            if (!Exited.Contains(player.NetId))
                return false;
        }

        return any;
    }

    internal static bool Releases(Edge edge, Rect2 movementWorld)
    {
        if (!_open || _edge != edge)
            return false;

        var center = movementWorld.GetCenter();
        if (!AlongContains(edge is Edge.Left or Edge.Right ? center.Y : center.X))
            return false;

        return edge switch
        {
            Edge.Right => center.X >= _interior.End.X - MouthReleasePx,
            Edge.Left => center.X <= _interior.Position.X + MouthReleasePx,
            Edge.Bottom => center.Y >= _interior.End.Y - MouthReleasePx,
            _ => center.Y <= _interior.Position.Y + MouthReleasePx,
        };
    }

    internal static bool TryPassHorizontal(
        bool toRight,
        float nodeY,
        Rect2 movementInNode,
        float wallNodeX,
        ref float nextX,
        ref float speedX)
    {
        if (!_open)
            return false;

        if (toRight && _edge != Edge.Right)
            return false;

        if (!toRight && _edge != Edge.Left)
            return false;

        var centerY = nodeY + movementInNode.GetCenter().Y;
        if (!AlongContains(centerY))
            return false;

        var limit = toRight ? wallNodeX + _pocket : wallNodeX - _pocket;
        if (toRight && nextX > limit)
        {
            nextX = limit;
            if (speedX > 0f)
                speedX = 0f;
        }
        else if (!toRight && nextX < limit)
        {
            nextX = limit;
            if (speedX < 0f)
                speedX = 0f;
        }

        return true;
    }

    internal static bool TryPassVertical(
        bool downward,
        float nodeX,
        Rect2 movementInNode,
        float wallNodeY,
        ref float nextY,
        ref float speedY)
    {
        if (!_open)
            return false;

        if (downward && _edge != Edge.Bottom)
            return false;

        if (!downward && _edge != Edge.Top)
            return false;

        var centerX = nodeX + movementInNode.GetCenter().X;
        if (!AlongContains(centerX))
            return false;

        var limit = downward ? wallNodeY + _pocket : wallNodeY - _pocket;
        if (downward && nextY > limit)
        {
            nextY = limit;
            if (speedY > 0f)
                speedY = 0f;
        }
        else if (!downward && nextY < limit)
        {
            nextY = limit;
            if (speedY < 0f)
                speedY = 0f;
        }

        return true;
    }

    internal static bool IsPocketNode(float nodeX, float nodeY, Rect2 movementInNode, Rect2 allowed)
    {
        if (!_open)
            return false;

        var center = new Vector2(nodeX, nodeY) + movementInNode.GetCenter();
        switch (_edge)
        {
            case Edge.Right:
                return AlongContains(center.Y)
                       && nodeX > allowed.End.X
                       && nodeX <= allowed.End.X + _pocket;
            case Edge.Left:
                return AlongContains(center.Y)
                       && nodeX < allowed.Position.X
                       && nodeX >= allowed.Position.X - _pocket;
            case Edge.Bottom:
                return AlongContains(center.X)
                       && nodeY > allowed.End.Y
                       && nodeY <= allowed.End.Y + _pocket;
            default:
                return AlongContains(center.X)
                       && nodeY < allowed.Position.Y
                       && nodeY >= allowed.Position.Y - _pocket;
        }
    }

    private static bool IsBeyond(DanmakuSoul soul)
    {
        if (!GodotObject.IsInstanceValid(soul.Node))
            return false;

        var center = soul.GetTrailSampleCenter();
        return _edge switch
        {
            Edge.Right => center.X >= _interior.End.X + BeyondPx,
            Edge.Left => center.X <= _interior.Position.X - BeyondPx,
            Edge.Bottom => center.Y >= _interior.End.Y + BeyondPx,
            _ => center.Y <= _interior.Position.Y - BeyondPx,
        };
    }

    private static bool AlongContains(float along) => along >= _along0 && along <= _along1;

    private static void ApplyGap(DanmakuArena arena)
    {
        if (arena.Node.GetNodeOrNull<Control>("Border") is not { } border)
            return;

        _border = border;
        var bw = DanmakuArena.FrameBorderWidth;
        var outer = arena.OuterSize;
        switch (_edge)
        {
            case Edge.Right:
                _hiddenEdge = FindEdge(border, "Right", 3);
                HideAndSplitVertical(border, _hiddenEdge, outer.X - bw, outer.Y, bw, _along0 + bw, _along1 + bw);
                break;
            case Edge.Left:
                _hiddenEdge = FindEdge(border, "Left", 2);
                HideAndSplitVertical(border, _hiddenEdge, 0f, outer.Y, bw, _along0 + bw, _along1 + bw);
                break;
            case Edge.Top:
                _hiddenEdge = FindEdge(border, "Top", 0);
                HideAndSplitHorizontal(border, _hiddenEdge, 0f, outer.X, bw, _along0 + bw, _along1 + bw);
                break;
            default:
                _hiddenEdge = FindEdge(border, "Bottom", 1);
                HideAndSplitHorizontal(border, _hiddenEdge, outer.Y - bw, outer.X, bw, _along0 + bw, _along1 + bw);
                break;
        }
    }

    private static void HideAndSplitVertical(
        Control border,
        Control? edge,
        float x,
        float outerHeight,
        float thickness,
        float gap0,
        float gap1)
    {
        if (edge != null)
            edge.Visible = false;

        gap0 = Mathf.Clamp(gap0, 0f, outerHeight);
        gap1 = Mathf.Clamp(gap1, 0f, outerHeight);
        AddGap(border, new Rect2(x, 0f, thickness, gap0));
        AddGap(border, new Rect2(x, gap1, thickness, Mathf.Max(0f, outerHeight - gap1)));
    }

    private static void HideAndSplitHorizontal(
        Control border,
        Control? edge,
        float y,
        float outerWidth,
        float thickness,
        float gap0,
        float gap1)
    {
        if (edge != null)
            edge.Visible = false;

        gap0 = Mathf.Clamp(gap0, 0f, outerWidth);
        gap1 = Mathf.Clamp(gap1, 0f, outerWidth);
        AddGap(border, new Rect2(0f, y, gap0, thickness));
        AddGap(border, new Rect2(gap1, y, Mathf.Max(0f, outerWidth - gap1), thickness));
    }

    private static void AddGap(Control border, Rect2 rect)
    {
        if (rect.Size.X <= 1f || rect.Size.Y <= 1f)
            return;

        border.AddChildSafely(new ColorRect
        {
            Name = "ByrdonisExitGap",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = DanmakuArena.FrameGreen,
            Position = rect.Position,
            Size = rect.Size,
        });
    }

    private static Control? FindEdge(Control border, string name, int index)
    {
        if (border.GetNodeOrNull<Control>(name) is { } named)
            return named;

        var children = border.GetChildren();
        return index < children.Count && children[index] is Control control ? control : null;
    }

    private static void FitFullEdge(Control edge, Edge side, Vector2 outer)
    {
        var bw = DanmakuArena.FrameBorderWidth;
        switch (side)
        {
            case Edge.Top:
                edge.Position = Vector2.Zero;
                edge.Size = new Vector2(outer.X, bw);
                break;
            case Edge.Bottom:
                edge.Position = new Vector2(0f, outer.Y - bw);
                edge.Size = new Vector2(outer.X, bw);
                break;
            case Edge.Left:
                edge.Position = Vector2.Zero;
                edge.Size = new Vector2(bw, outer.Y);
                break;
            default:
                edge.Position = new Vector2(outer.X - bw, 0f);
                edge.Size = new Vector2(bw, outer.Y);
                break;
        }
    }
}
