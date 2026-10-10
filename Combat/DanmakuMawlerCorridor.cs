using Godot;

namespace BBT_STR.Combat;

/// <summary>蛮兽撕扯扁框：7 列，高度对齐爪痕贴图。</summary>
internal static class DanmakuMawlerCorridor
{
    internal const int ColumnCount = 7;

    internal const float StrikeNativeWidth = 40f;

    internal const float StrikeNativeHeight = 56f;

    internal static Vector2 ComputeOuterSize()
    {
        const float borderWidth = 12f;
        var interiorH = StrikeNativeHeight;
        var outerH = interiorH + borderWidth * 2f;
        var minInteriorW = ColumnCount * StrikeNativeWidth;
        var defaultInteriorW = DanmakuArena.ArenaSize - borderWidth * 2f;
        var interiorW = Mathf.Max(minInteriorW, defaultInteriorW + StrikeNativeWidth);
        return new Vector2(interiorW + borderWidth * 2f, outerH);
    }

    internal static void Apply(DanmakuArena arena)
    {
        arena.SetOuterSize(ComputeOuterSize(), allowThinHeight: true);
        foreach (var soul in arena.Souls)
        {
            if (GodotObject.IsInstanceValid(soul.Node))
                soul.ResetToCenter();
        }

        arena.BulletField.ConfigureBounds(arena.BulletCoordinateBounds);
    }

    internal static Rect2 GetColumnRect(Rect2 bounds, int columnIndex)
    {
        var i = Mathf.Clamp(columnIndex, 0, ColumnCount - 1);
        var width = bounds.Size.X / ColumnCount;
        return new Rect2(
            bounds.Position.X + i * width,
            bounds.Position.Y,
            width,
            bounds.Size.Y);
    }
}
