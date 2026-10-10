using Godot;

namespace BBT_STR.Combat;

/// <summary>战斗场景全局坐标 ↔ 弹场 <see cref="DanmakuArena.Interior"/> 局部坐标。</summary>
internal static class DanmakuCoordBridge
{
    /// <summary>将画布全局坐标转为弹场可玩区局部坐标（可落在框外）。</summary>
    internal static Vector2? TryGlobalToBulletField(Vector2 globalPosition)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return null;

        var interior = arena.Interior;
        if (!GodotObject.IsInstanceValid(interior) || !interior.IsInsideTree())
            return null;

        return interior.GetGlobalTransformWithCanvas().AffineInverse() * globalPosition;
    }

    /// <summary>弹场局部 → 画布全局。</summary>
    internal static Vector2? TryBulletFieldToGlobal(Vector2 fieldLocal)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return null;

        var interior = arena.Interior;
        if (!GodotObject.IsInstanceValid(interior) || !interior.IsInsideTree())
            return null;

        return interior.GetGlobalTransformWithCanvas() * fieldLocal;
    }
}
