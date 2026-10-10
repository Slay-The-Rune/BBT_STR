using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// 红魂动态实心（排出盾等）：AABB 推挤，与蓝魂跑酷实心分开。
/// </summary>
internal static class DanmakuSoulPushSolids
{
    private static Rect2? _solid;

    internal static bool HasSolid => _solid != null;

    internal static void Set(Rect2 solid)
    {
        if (solid.Size.X <= 0f || solid.Size.Y <= 0f)
        {
            _solid = null;
            return;
        }

        _solid = solid;
    }

    internal static void Clear() => _solid = null;

    internal static void Resolve(DanmakuSoul soul)
    {
        if (_solid is not Rect2 solid || !GodotObject.IsInstanceValid(soul.Node))
            return;

        var movement = soul.GetMovementBoundsInNode();
        var rect = new Rect2(soul.Node.Position + movement.Position, movement.Size);
        if (!rect.Intersects(solid))
            return;

        var overlapLeft = rect.End.X - solid.Position.X;
        var overlapRight = solid.End.X - rect.Position.X;
        var overlapTop = rect.End.Y - solid.Position.Y;
        var overlapBottom = solid.End.Y - rect.Position.Y;
        var minX = Mathf.Min(overlapLeft, overlapRight);
        var minY = Mathf.Min(overlapTop, overlapBottom);

        if (minX <= minY)
        {
            soul.Node.Position += overlapLeft < overlapRight
                ? new Vector2(-overlapLeft, 0f)
                : new Vector2(overlapRight, 0f);
        }
        else
        {
            soul.Node.Position += overlapTop < overlapBottom
                ? new Vector2(0f, -overlapTop)
                : new Vector2(0f, overlapBottom);
        }
    }
}
