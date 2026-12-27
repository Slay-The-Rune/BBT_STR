using Godot;

namespace BBT_STR.Combat.Celeste;

/// <summary>跨回合的房间进度，场景节点销毁时仍可读取。</summary>
internal sealed class CelesteRoomProgress(CelesteMap map)
{
    private const float NeighborTolerance = 8f;
    private const float SpawnMargin = 14f;
    private readonly Dictionary<ulong, Vector2> _exitSpawns = [];
    private readonly HashSet<int> _collected = [];
    private readonly HashSet<(ulong Player, int Entity)> _bankedEggs = [];
    private readonly HashSet<int> _openedLocks = [];
    private readonly HashSet<(string Room, int Entity)> _brokenWalls = [];
    private int _keys;

    internal CelesteMap Map { get; } = map;
    internal CelesteRoom Room { get; private set; } = map.FindRoom("A") ?? map.FirstRoom();
    internal string PreviousRoom { get; private set; } = "";

    internal int Keys
    {
        get => _keys;
        set => _keys = Math.Max(0, value);
    }

    internal void EnterRoom(string name)
    {
        if (Map.FindRoom(name) is { } room)
            Room = room;
    }

    internal void RememberExit(ulong player, string nextRoom, Vector2 local)
    {
        if (Room.Name != nextRoom)
            PreviousRoom = Room.Name;

        EnterRoom(nextRoom);
        _exitSpawns[player] = local;
    }

    internal bool TryResolveExit(CelesteRoom from, Vector2 world, out CelesteRoom next, out Vector2 local)
    {
        local = default;
        if (!Map.TryFindNeighbor(from, world, NeighborTolerance, out next) || next.Name == PreviousRoom)
            return false;

        var offset = world - next.Origin;
        local = new Vector2(
            Mathf.Clamp(offset.X, SpawnMargin, next.Width - SpawnMargin),
            Mathf.Clamp(offset.Y, SpawnMargin, next.Height - SpawnMargin));
        return true;
    }

    internal bool TryGetSpawnLocal(ulong player, out Vector2 local) => _exitSpawns.TryGetValue(player, out local);
    internal void ClearSpawns() => _exitSpawns.Clear();
    internal bool TryBankEgg(ulong player, int entityId) =>
        Room.Entities.Any(e => e.Name == "strawberry" && e.Id == entityId)
        && _bankedEggs.Add((player, entityId));
    internal bool TryBreakWall(int entityId) =>
        Room.Entities.Any(e => e.Name == "dashBlock" && e.Id == entityId
            && e.Raw.AttrBool("canDash", true) && e.Raw.AttrBool("permanent", true))
        && _brokenWalls.Add((Room.Name, entityId));
    internal bool IsWallBroken(int entityId) => _brokenWalls.Contains((Room.Name, entityId));
    internal bool IsCollected(int entityId) => _collected.Contains(entityId);
    internal void MarkCollected(int entityId) => _collected.Add(entityId);
    internal bool IsLockOpen(int entityId) => _openedLocks.Contains(entityId);
    internal void MarkLockOpen(int entityId) => _openedLocks.Add(entityId);
}
