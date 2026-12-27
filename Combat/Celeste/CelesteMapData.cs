using Godot;

namespace BBT_STR.Combat.Celeste;

internal sealed class CelesteEntity
{
    internal required string Name { get; init; }

    internal int Id { get; init; }

    internal float X { get; init; }

    internal float Y { get; init; }

    internal float Width { get; init; }

    internal float Height { get; init; }

    internal required CelesteBinaryPacker.Element Raw { get; init; }

    internal readonly List<Vector2> Nodes = [];
}

internal sealed class CelesteRoom
{
    internal required string Name { get; init; }

    internal float X { get; init; }

    internal float Y { get; init; }

    internal int Width { get; init; }

    internal int Height { get; init; }

    internal Vector2 Origin => new(X, Y);

    internal Rect2 Bounds => new(X, Y, Width, Height);

    internal int TileColumns => Math.Max(1, Width / 8);

    internal int TileRows => Math.Max(1, Height / 8);

    internal required bool[,] Solids { get; init; }

    internal required List<CelesteEntity> Entities { get; init; }

    internal required List<CelesteEntity> Triggers { get; init; }

    // Local map pixels. A field may be stored outside its owning level by Lönn.
    internal List<Rect2> EggBlockFields { get; } = [];

    internal bool BlocksEggBank(Rect2 body, float scale)
    {
        var local = new Rect2(body.Position / scale, body.Size / scale);
        foreach (var field in EggBlockFields)
            if (field.Intersects(local))
                return true;
        return false;
    }

    internal CelesteEntity? FirstPlayer()
    {
        CelesteEntity? fallback = null;
        foreach (var entity in Entities)
        {
            if (entity.Name != "player")
                continue;

            fallback ??= entity;
            if (entity.Raw.AttrBool("isDefaultSpawn"))
                return entity;
        }

        return fallback;
    }
}

internal sealed class CelesteMap
{
    internal required string SourceName { get; init; }

    internal required List<CelesteRoom> Rooms { get; init; }

    internal CelesteRoom? FindRoom(string name)
    {
        foreach (var room in Rooms)
        {
            if (room.Name == name)
                return room;
        }

        return null;
    }

    internal CelesteRoom FirstRoom() => Rooms[0];

    internal bool TryFindNeighbor(CelesteRoom from, Vector2 world, float inflate, out CelesteRoom room)
    {
        foreach (var candidate in Rooms)
        {
            if (candidate.Name == from.Name)
                continue;

            if (candidate.Bounds.HasPoint(world))
            {
                room = candidate;
                return true;
            }
        }

        foreach (var candidate in Rooms)
        {
            if (candidate.Name == from.Name)
                continue;

            if (candidate.Bounds.Grow(inflate).HasPoint(world))
            {
                room = candidate;
                return true;
            }
        }

        room = null!;
        return false;
    }

    internal static List<Rect2> MeshSolids(bool[,] solids, float tilePx)
    {
        var cols = solids.GetLength(0);
        var rows = solids.GetLength(1);
        var used = new bool[cols, rows];
        var rects = new List<Rect2>();

        for (var y = 0; y < rows; y++)
        {
            for (var x = 0; x < cols; x++)
            {
                if (!solids[x, y] || used[x, y])
                    continue;

                var w = 1;
                while (x + w < cols && solids[x + w, y] && !used[x + w, y])
                    w++;

                var h = 1;
                var grew = true;
                while (grew && y + h < rows)
                {
                    for (var dx = 0; dx < w; dx++)
                    {
                        if (!solids[x + dx, y + h] || used[x + dx, y + h])
                        {
                            grew = false;
                            break;
                        }
                    }

                    if (grew)
                        h++;
                }

                for (var dy = 0; dy < h; dy++)
                {
                    for (var dx = 0; dx < w; dx++)
                        used[x + dx, y + dy] = true;
                }

                rects.Add(new Rect2(x * tilePx, y * tilePx, w * tilePx, h * tilePx));
            }
        }

        return rects;
    }

    internal static CelesteMap FromRoot(CelesteBinaryPacker.Element root, string sourceName)
    {
        var rooms = new List<CelesteRoom>();
        var levels = root.Child("levels") ?? root;
        foreach (var level in levels.ChildrenNamed("level"))
            rooms.Add(ReadRoom(level));

        if (rooms.Count == 0)
            throw new InvalidDataException($"Celeste map '{sourceName}' has no rooms.");

        // Project rectangles once. In BQ one of E's fields covers D's middle island.
        foreach (var owner in rooms)
        foreach (var entity in owner.Entities.Concat(owner.Triggers))
        {
            if (entity.Name != "blockField" || entity.Width <= 0 || entity.Height <= 0)
                continue;
            var field = new Rect2(owner.X + entity.X, owner.Y + entity.Y, entity.Width, entity.Height);
            foreach (var room in rooms)
                if (room.Bounds.Intersects(field))
                    room.EggBlockFields.Add(new Rect2(field.Position - room.Origin, field.Size));
        }

        return new CelesteMap { SourceName = sourceName, Rooms = rooms };
    }

    private static CelesteRoom ReadRoom(CelesteBinaryPacker.Element level)
    {
        var width = Math.Max(8, level.AttrInt("width"));
        var height = Math.Max(8, level.AttrInt("height"));
        var cols = width / 8;
        var rows = height / 8;
        var solids = new bool[cols, rows];
        var text = level.Child("solids")?.AttrString("innerText") ?? level.AttrString("solids");
        ParseSolidText(text, solids);

        var entities = new List<CelesteEntity>();
        var bag = level.Child("entities");
        if (bag != null)
        {
            foreach (var raw in bag.Children)
                entities.Add(ReadEntity(raw));
        }

        var triggers = new List<CelesteEntity>();
        var triggerBag = level.Child("triggers");
        if (triggerBag != null)
        {
            foreach (var raw in triggerBag.Children)
                triggers.Add(ReadEntity(raw));
        }

        return new CelesteRoom
        {
            Name = level.AttrString("name"),
            X = level.AttrFloat("x"),
            Y = level.AttrFloat("y"),
            Width = width,
            Height = height,
            Solids = solids,
            Entities = entities,
            Triggers = triggers,
        };
    }

    private static void ParseSolidText(string text, bool[,] solids)
    {
        if (string.IsNullOrEmpty(text))
            return;

        var cols = solids.GetLength(0);
        var rows = solids.GetLength(1);
        var y = 0;
        var x = 0;
        foreach (var ch in text)
        {
            if (ch is '\r')
                continue;

            if (ch is '\n')
            {
                y++;
                x = 0;
                if (y >= rows)
                    break;
                continue;
            }

            if (y < rows && x < cols)
                solids[x, y] = ch is not ('0' or ' ' or '\0');

            x++;
        }
    }

    private static CelesteEntity ReadEntity(CelesteBinaryPacker.Element raw)
    {
        var entity = new CelesteEntity
        {
            Name = raw.Name,
            Id = raw.AttrInt("id"),
            X = raw.AttrFloat("x"),
            Y = raw.AttrFloat("y"),
            Width = raw.AttrFloat("width"),
            Height = raw.AttrFloat("height"),
            Raw = raw,
        };

        foreach (var node in raw.ChildrenNamed("node"))
            entity.Nodes.Add(new Vector2(node.AttrFloat("x"), node.AttrFloat("y")));

        return entity;
    }
}
