using Godot;

namespace BBT_STR.Combat.Celeste;

/// <summary>按半格从内向外搜索入场或重生位置，场景负责提供当前移动碰撞。</summary>
internal static class CelesteSpawnPlacement
{
    private const float RoomMargin = 2f;
    private const int SearchRings = 8;

    internal static Vector2? FindRelocation(
        Vector2 origin, Rect2 movement, Vector2 roomSize, float tileSize,
        Func<Vector2, Rect2, bool> intersectsMovement)
    {
        if (IsFree(origin))
            return null;

        var step = tileSize * 0.5f;
        for (var ring = 1; ring <= SearchRings; ring++)
        {
            for (var dy = -ring; dy <= ring; dy++)
            {
                for (var dx = -ring; dx <= ring; dx++)
                {
                    if (Math.Abs(dx) != ring && Math.Abs(dy) != ring)
                        continue;

                    var position = origin + new Vector2(dx, dy) * step;
                    if (IsFree(position))
                        return position;
                }
            }
        }

        return null;

        bool IsFree(Vector2 position)
        {
            var world = new Rect2(position + movement.Position, movement.Size);
            return world.Position.X >= RoomMargin && world.End.X <= roomSize.X - RoomMargin
                && world.Position.Y >= RoomMargin && world.End.Y <= roomSize.Y - RoomMargin
                && !intersectsMovement(position, movement);
        }
    }
}
