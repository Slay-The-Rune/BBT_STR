using System.Reflection;
using Godot;

namespace BBT_STR.Combat.Celeste;

/// <summary>Six Lönn rooms share collision coordinates. An internal seam never exits the encounter.</summary>
internal sealed class HunterKillerMaze
{
    internal const string Resource = "BBT_STR/maps/HunterKiller.bin";
    internal const int Width = 320, Height = 192, Columns = 3, Count = 6;
    internal static readonly Vector2 RoomSize = new(Width, Height);
    internal static readonly Rect2 Bounds = new(0, 0, Width * Columns, Height * 2);
    private static readonly Lazy<HunterKillerMaze> Bundled = new(Load);
    internal static HunterKillerMaze Map => Bundled.Value;

    internal readonly record struct Door(int A, int B, Vector2 Center)
    {
        internal int Other(int room) => room == A ? B : room == B ? A : -1;
    }

    private readonly List<Rect2> _walls;
    internal CelesteRoom World { get; }
    internal Vector2 Spawn { get; }
    internal Vector2 Hunter { get; }
    internal Rect2 Bridge { get; }
    internal int BridgeId { get; }
    internal Rect2 Membrane { get; }
    internal IReadOnlyList<Door> Doors { get; }

    internal static int Room(Vector2 point) =>
        Math.Clamp((int)(point.X / Width), 0, 2) + (point.Y >= Height ? Columns : 0);

    internal static Vector2 Origin(int room) => new(room % Columns * Width, room / Columns * Height);

    internal static bool Neighbors(int a, int b) => a is >= 0 and < Count && b is >= 0 and < Count
        && (Math.Abs(a - b) == Columns || (a / Columns == b / Columns && Math.Abs(a - b) == 1));

    private static HunterKillerMaze Load()
    {
        using var bytes = Assembly.GetExecutingAssembly().GetManifestResourceStream(Resource)
            ?? throw new InvalidDataException("Missing HunterKiller.bin");
        return new HunterKillerMaze(CelesteMap.FromRoot(CelesteBinaryPacker.Read(bytes), Resource));
    }

    internal HunterKillerMaze(CelesteMap source)
    {
        var tiles = new bool[Width * Columns / 8, Height * 2 / 8];
        var entities = new List<CelesteEntity>();
        if (source.Rooms.Count != Count)
            throw new InvalidDataException("Expected exactly six rooms.");
        for (var i = 0; i < Count; i++)
        {
            var room = source.FindRoom(((char)('A' + i)).ToString());
            if (room == null || room.Origin != Origin(i) || room.Width != Width || room.Height != Height
                || room.Triggers.Count != 0 || room.FirstPlayer() == null)
                throw new InvalidDataException($"Invalid hunting room {i}.");
            for (var x = 0; x < room.TileColumns; x++)
                for (var y = 0; y < room.TileRows; y++)
                    tiles[(int)room.X / 8 + x, (int)room.Y / 8 + y] = room.Solids[x, y];

            foreach (var e in room.Entities)
            {
                // The other five starts are for isolated room previews in Lönn.
                if (e.Name == "player" && i != 0)
                    continue;
                var placed = new CelesteEntity
                {
                    Raw = e.Raw, Id = e.Id, Name = e.Name, Width = e.Width, Height = e.Height,
                    X = room.X + e.X, Y = room.Y + e.Y,
                };
                foreach (var point in e.Nodes) placed.Nodes.Add(point + room.Origin);
                entities.Add(placed);
            }
        }

        World = new CelesteRoom
        {
            Name = "HunterKiller", Width = Width * Columns, Height = Height * 2,
            Solids = tiles, Entities = entities, Triggers = [],
        };
        var player = entities.Single(e => e.Name == "player");
        var hunter = entities.Single(e => e.Name == "seeker");
        var bridge = entities.Single(e => e.Name == "crumbleBlock");
        var membrane = entities.Single(e => e.Name == "seekerBarrier");
        Spawn = new Vector2(player.X, player.Y - 5.5f);
        Hunter = new Vector2(hunter.X, hunter.Y);
        Bridge = new Rect2(bridge.X, bridge.Y, bridge.Width, 8);
        BridgeId = bridge.Id;
        // The translucent fringe is not a refuge. A two-pixel spine blocks the hunter,
        // while a heart standing astride it still exposes one side to a warned strike.
        Membrane = new Rect2(membrane.X + membrane.Width / 2 - 1, membrane.Y, 2, membrane.Height);
        Doors = FindDoors(tiles);
        _walls = CelesteMap.MeshSolids(tiles, 8f);
        _walls.Add(Membrane);
    }

    private static List<Door> FindDoors(bool[,] tiles)
    {
        var result = new List<Door>();
        for (int a = 0; a < Count; a++)
        for (int b = a + 1; b < Count; b++)
        {
            if (!Neighbors(a, b)) continue;
            var horizontal = b - a == 1;
            var x = (int)Origin(b).X / 8;
            var y = (int)Origin(b).Y / 8;
            var open = new List<int>();
            for (var n = 0; n < (horizontal ? Height : Width) / 8; n++)
            {
                var col = x + (horizontal ? 0 : n);
                var row = y + (horizontal ? n : 0);
                if (!tiles[col, row] && !tiles[col - (horizontal ? 1 : 0), row - (horizontal ? 0 : 1)])
                    open.Add(n);
            }
            if (open.Count < 4 || open[^1] - open[0] + 1 != open.Count)
                throw new InvalidDataException($"Invalid passage {a} to {b}.");
            var along = 4f * (open[0] + open[^1] + 1);
            result.Add(new(a, b, Origin(b) + (horizontal ? new Vector2(0, along) : new Vector2(along, 0))));
        }
        return result;
    }

    internal bool Clear(Vector2 p, float radius, bool bridge, bool blockHunter = true)
    {
        var body = new Rect2(p.X - radius, p.Y - radius, 2 * radius, 2 * radius);
        if (!Bounds.Encloses(body) || (bridge && Bridge.Intersects(body)) || (blockHunter && Membrane.Intersects(body)))
            return false;
        for (var y = (int)(body.Position.Y / 8); y <= (int)((body.End.Y - 0.001f) / 8); y++)
            for (var x = (int)(body.Position.X / 8); x <= (int)((body.End.X - 0.001f) / 8); x++)
                if (World.Solids[x, y]) return false;
        return true;
    }

    // The same swept hull clips the warning, the attack and the pursuit.
    internal Vector2 Clip(Vector2 from, Vector2 to, float radius, bool bridge, int room = -1)
    {
        var delta = to - from;
        if (delta.LengthSquared() < 0.000001f) return from;
        var limit = 1f;
        foreach (var wall in _walls)
            ClipWall(wall.Grow(radius), from, delta, ref limit);
        if (bridge) ClipWall(Bridge.Grow(radius), from, delta, ref limit);
        if (room >= 0)
        {
            var start = Origin(room);
            var end = start + RoomSize;
            if (delta.X > 0) limit = Math.Min(limit, (end.X - from.X) / delta.X);
            if (delta.X < 0) limit = Math.Min(limit, (start.X - from.X) / delta.X);
            if (delta.Y > 0) limit = Math.Min(limit, (end.Y - from.Y) / delta.Y);
            if (delta.Y < 0) limit = Math.Min(limit, (start.Y - from.Y) / delta.Y);
        }
        if (limit >= 1f && (room < 0 || Room(to) == room)) return to;
        return from + delta * Math.Max(0, limit - 0.01f / delta.Length());
    }

    private static void ClipWall(Rect2 wall, Vector2 from, Vector2 delta, ref float limit)
    {
        var near = 0f;
        var far = limit;
        if (Cross(from.X, delta.X, wall.Position.X, wall.End.X, ref near, ref far)
            && Cross(from.Y, delta.Y, wall.Position.Y, wall.End.Y, ref near, ref far))
            limit = near;
    }

    private static bool Cross(float at, float speed, float min, float max, ref float near, ref float far)
    {
        if (Math.Abs(speed) < 0.000001f) return at > min && at < max;
        var a = (min - at) / speed;
        var b = (max - at) / speed;
        near = Math.Max(near, Math.Min(a, b));
        far = Math.Min(far, Math.Max(a, b));
        return near < far;
    }
}

/// <summary>8px grid, fixed neighbor order, no global RNG or per-frame heap churn.</summary>
internal sealed class HunterNavigation(HunterKillerMaze map)
{
    internal const float Radius = 5f;
    private const int Stride = HunterKillerMaze.Width * 3 / 8 + 1;
    private const int Cells = Stride * (HunterKillerMaze.Height * 2 / 8 + 1);
    private static readonly int[] Steps = [1, Stride, -1, -Stride];
    private readonly int[] _queue = new int[Cells], _parents = new int[Cells];
    private readonly bool[] _open = new bool[Cells];
    private bool? _hasBridge;

    private static Vector2 Center(int index) => new(index % Stride * 8, index / Stride * 8);

    internal Vector2 Next(Vector2 from, Vector2 goal, bool bridge)
    {
        if (map.Clip(from, goal, Radius, bridge).IsEqualApprox(goal)) return goal;
        if (_hasBridge != bridge)
        {
            for (int i = 0; i < Cells; i++) _open[i] = map.Clear(Center(i), Radius, bridge);
            _hasBridge = bridge;
        }

        // Use a visible grid point, including when the target stands inside the membrane.
        var start = -1;
        var nearest = float.MaxValue;
        for (int i = 0; i < Cells; i++)
        {
            if (!_open[i]) continue;
            var dist = Center(i).DistanceSquaredTo(from);
            if (dist > 256f || dist >= nearest || !map.Clip(from, Center(i), Radius, bridge).IsEqualApprox(Center(i)))
                continue;
            nearest = dist;
            start = i;
        }
        if (start < 0) return from;

        Array.Fill(_parents, -1);
        _parents[start] = start;
        _queue[0] = start;
        var best = start;
        var remaining = float.MaxValue;
        for (int read = 0, write = 1; read < write; read++)
        {
            var current = _queue[read];
            var dist = Center(current).DistanceSquaredTo(goal);
            if (dist < remaining)
            {
                remaining = dist;
                best = current;
                if (remaining < 16f) break;
            }

            foreach (var offset in Steps)
            {
                var next = current + offset;
                // Closed perimeter cells are never enqueued.
                if (!_open[next] || _parents[next] != -1) continue;
                _parents[next] = current;
                _queue[write++] = next;
            }
        }
        while (best != start && !map.Clip(from, Center(best), Radius, bridge).IsEqualApprox(Center(best)))
            best = _parents[best];
        return Center(best);
    }
}
