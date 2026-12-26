using Godot;

namespace BBT_STR.Combat.Celeste;

internal enum CelesteRoomExitResult
{
    None,
    NextRoom,
    Void,
}

/// <summary>本次开框的出口宽限和玩家离场状态。跨回合进度由 <see cref="CelesteRoomProgress"/> 保存。</summary>
internal sealed class CelesteRoomExitTracker(CelesteRoom room, float scale)
{
    private const float ExitSlopPx = 8f;
    private const float VoidSlopPx = 48f;

    private readonly Vector2 _scaledSize = new(room.Width * scale, room.Height * scale);
    private readonly Dictionary<ulong, (string Destination, Vector2 Spawn)> _exited = [];
    private float _enterGrace = 0.5f;

    internal void Advance(float dt) => _enterGrace = Mathf.Max(0f, _enterGrace - dt);

    internal bool HasExited(ulong player) => _exited.ContainsKey(player);

    // Keep the source room (and its pickups) current until every living peer has left.
    internal void Commit(CelesteRoomProgress? progress)
    {
        if (progress?.Room != room || _exited.Count == 0)
            return;

        // If a custom map forks, use the same exit on every machine regardless of packet order.
        var destination = _exited.MinBy(pair => pair.Key).Value.Destination;
        foreach (var (player, exit) in _exited)
            if (exit.Destination == destination)
                progress.RememberExit(player, destination, exit.Spawn);
    }

    internal CelesteRoomExitResult Check(ulong player, Vector2 center, CelesteRoomProgress? progress)
    {
        if (_enterGrace > 0f || HasExited(player) || !IsOutside(center, ExitSlopPx))
            return CelesteRoomExitResult.None;

        if (ConfirmExit(player, center / scale, progress))
            return CelesteRoomExitResult.NextRoom;

        return IsOutside(center, VoidSlopPx) ? CelesteRoomExitResult.Void : CelesteRoomExitResult.None;
    }

    // A peer has already applied its own entry grace and scale. Validate the neighbor on our map.
    internal bool ConfirmExit(ulong player, Vector2 roomPoint, CelesteRoomProgress? progress)
    {
        if (progress == null || HasExited(player) || !roomPoint.IsFinite()
            || !IsOutside(roomPoint * scale, 0)
            || !progress.TryResolveExit(room, room.Origin + roomPoint, out var next, out var local))
            return false;

        _exited.Add(player, (next.Name, local));
        return true;
    }

    private bool IsOutside(Vector2 center, float margin) =>
        center.X < -margin || center.Y < -margin
        || center.X > _scaledSize.X + margin || center.Y > _scaledSize.Y + margin;
}
