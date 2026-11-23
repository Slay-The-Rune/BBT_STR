using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat.Celeste;

/// <summary>绘制房间地形，并同步出口挡块的碰撞与显示。</summary>
internal sealed class CelesteRoomTerrain(Control root, CelesteRoom room, float scale)
{
    internal const int TerrainZ = 2;

    /// <summary>DR 战斗框内底：略偏绿，和纯黑虚空分开。</summary>
    private static readonly Color TerrainFill = new("001c08");
    private static readonly Color TerrainSeam = new("003b14");
    private static readonly Color TerrainEdge = DanmakuArena.FrameGreen;

    private readonly float _tile = 8f * scale;
    private readonly List<ExitGate> _exitGates = [];
    private readonly HashSet<(int X, int Y)> _exitTiles = [];
    private readonly HashSet<(int X, int Y)> _fakeTiles = [];

    private float EdgePx => Mathf.Max(3f, Mathf.Round(_tile * 0.18f));

    internal void Build()
    {
        root.AddChildSafely(new ColorRect
        {
            Name = "RoomVoid",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = Vector2.Zero,
            Size = new Vector2(room.Width, room.Height) * scale,
            Color = Colors.Black,
            ZIndex = -2,
        });
        foreach (var rect in CelesteMap.MeshSolids(room.Solids, _tile))
        {
            DanmakuParkourSolids.Add(rect);
            AddFill(rect, TerrainFill, "SolidFill");
        }

        IndexTiles("exitBlock", _exitTiles);
        AddSolidSilhouette();
        IndexTiles("fakeWall", _fakeTiles);
    }

    internal void AddExitGate(CelesteEntity entity, Rect2 rect)
    {
        var node = new Control
        {
            Name = $"Exit_{entity.Id}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = rect.Position,
            Size = rect.Size,
            ZIndex = TerrainZ,
        };
        root.AddChildSafely(node);
        node.AddChildSafely(new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = rect.Size,
            Color = TerrainFill,
        });

        var tileX = Mathf.RoundToInt(entity.X / 8f);
        var tileY = Mathf.RoundToInt(entity.Y / 8f);
        var tilesW = Mathf.Max(1, Mathf.RoundToInt(rect.Size.X / _tile));
        var tilesH = Mathf.Max(1, Mathf.RoundToInt(rect.Size.Y / _tile));
        var gate = new ExitGate(entity.Id, node, rect);
        AddExitEdges(node, tileX, tileY, tilesW, tilesH);
        AddExitLips(gate, tileX, tileY, tilesW, tilesH);
        DanmakuParkourSolids.SetDynamic(entity.Id, rect);
        _exitGates.Add(gate);
    }

    /// <summary>
    /// 朝空气的一侧保留绿边。贴着地形或另一块 Exit 的一侧只留 1 像素接缝，和实心图格内部一样。
    /// 竖缝画在左块的右边，横缝画在上块的下边。
    /// </summary>
    private void AddExitEdges(Control node, int tileX, int tileY, int tilesW, int tilesH)
    {
        var t = _tile;
        var b = EdgePx;
        for (var x = 0; x < tilesW; x++)
        {
            if (!IsFilledTile(tileX + x, tileY - 1))
                AddStrip(node, x * t, 0f, t, b);

            if (!IsFilledTile(tileX + x, tileY + tilesH))
                AddStrip(node, x * t, tilesH * t - b, t, b);
            else
                AddSeam(node, x * t, tilesH * t - 1f, t, 1f);
        }

        for (var y = 0; y < tilesH; y++)
        {
            if (!IsFilledTile(tileX - 1, tileY + y))
                AddStrip(node, 0f, y * t, b, t);

            if (!IsFilledTile(tileX + tilesW, tileY + y))
                AddStrip(node, tilesW * t - b, y * t, b, t);
            else
                AddSeam(node, tilesW * t - 1f, y * t, 1f, t);
        }
    }

    /// <summary>Exit 透明时，旁边的实心块补回自己的绿边；Exit 显示后这条边淡出。</summary>
    private void AddExitLips(ExitGate gate, int tileX, int tileY, int tilesW, int tilesH)
    {
        var t = _tile;
        var b = EdgePx;
        var origin = gate.Rect.Position;
        for (var x = 0; x < tilesW; x++)
        {
            if (HasSolidTile(tileX + x, tileY - 1))
                gate.Lips.Add(AddLip(new Rect2(origin.X + x * t, origin.Y - b, t, b)));

            if (HasSolidTile(tileX + x, tileY + tilesH))
                gate.Lips.Add(AddLip(new Rect2(origin.X + x * t, origin.Y + tilesH * t, t, b)));
        }

        for (var y = 0; y < tilesH; y++)
        {
            if (HasSolidTile(tileX - 1, tileY + y))
                gate.Lips.Add(AddLip(new Rect2(origin.X - b, origin.Y + y * t, b, t)));

            if (HasSolidTile(tileX + tilesW, tileY + y))
                gate.Lips.Add(AddLip(new Rect2(origin.X + tilesW * t, origin.Y + y * t, b, t)));
        }
    }

    private ColorRect AddLip(Rect2 rect)
    {
        var lip = new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = rect.Position,
            Size = rect.Size,
            Color = TerrainEdge,
            Modulate = new Color(1f, 1f, 1f, 0f),
            ZIndex = TerrainZ,
        };
        root.AddChildSafely(lip);
        return lip;
    }

    private void IndexTiles(string entityName, HashSet<(int X, int Y)> tiles)
    {
        foreach (var entity in room.Entities)
        {
            if (entity.Name != entityName)
                continue;

            var tileX = Mathf.RoundToInt(entity.X / 8f);
            var tileY = Mathf.RoundToInt(entity.Y / 8f);
            var tilesW = Mathf.Max(1, Mathf.RoundToInt((entity.Width > 0f ? entity.Width : 8f) / 8f));
            var tilesH = Mathf.Max(1, Mathf.RoundToInt((entity.Height > 0f ? entity.Height : 8f) / 8f));
            for (var y = 0; y < tilesH; y++)
            {
                for (var x = 0; x < tilesW; x++)
                    tiles.Add((tileX + x, tileY + y));
            }
        }
    }

    internal void AwakeExitGates(DanmakuSoul? soul)
    {
        if (soul == null || !GodotObject.IsInstanceValid(soul.Node))
            return;

        var body = soul.GetMovementWorldRect();
        foreach (var gate in _exitGates)
        {
            if (!body.Intersects(gate.Rect))
                continue;

            gate.Solid = false;
            gate.Alpha = 0f;
            DanmakuParkourSolids.RemoveDynamic(gate.Id);
            ApplyExitVisual(gate);
        }
    }

    internal void TickExitGates(DanmakuSoul? soul, float dt)
    {
        var body = soul != null && GodotObject.IsInstanceValid(soul.Node)
            ? soul.GetMovementWorldRect()
            : default;
        foreach (var gate in _exitGates)
        {
            if (!gate.Solid && (soul == null || !body.Intersects(gate.Rect)))
            {
                gate.Solid = true;
                DanmakuParkourSolids.SetDynamic(gate.Id, gate.Rect);
            }

            if (!gate.Solid)
            {
                ApplyExitVisual(gate);
                continue;
            }

            gate.Alpha = Mathf.MoveToward(gate.Alpha, 1f, dt);
            ApplyExitVisual(gate);
        }
    }

    private static void ApplyExitVisual(ExitGate gate)
    {
        var alpha = gate.Solid ? gate.Alpha : 0f;
        gate.Node.Modulate = new Color(1f, 1f, 1f, alpha);
        var lip = new Color(1f, 1f, 1f, 1f - alpha);
        foreach (var edge in gate.Lips)
            edge.Modulate = lip;
    }

    private static void AddSeam(Control parent, float x, float y, float w, float h)
    {
        parent.AddChildSafely(new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = new Vector2(x, y),
            Size = new Vector2(Mathf.Max(1f, w), Mathf.Max(1f, h)),
            Color = TerrainSeam,
        });
    }

    private void AddFill(Rect2 rect, Color color, string name)
    {
        var node = new ColorRect
        {
            Name = name,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = rect.Position,
            Size = rect.Size,
            Color = color,
            ZIndex = TerrainZ,
        };
        root.AddChildSafely(node);
    }

    internal void AddJumpThruVisual(Rect2 rect)
    {
        var lip = Mathf.Max(3f, _tile * 0.2f);
        var bodyH = Mathf.Max(lip * 2.2f, _tile * 0.42f);
        var body = new Rect2(rect.Position, new Vector2(rect.Size.X, bodyH));
        AddFill(body, TerrainFill, "JumpThru");
        AddFill(new Rect2(rect.Position, new Vector2(rect.Size.X, lip)), TerrainEdge, "JumpThruLip");
    }

    internal Control AddGrowtangle(Rect2 rect, string name)
    {
        var holder = new Control
        {
            Name = name,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = rect.Position,
            Size = rect.Size,
            ZIndex = TerrainZ,
        };
        root.AddChildSafely(holder);
        var b = EdgePx;
        holder.AddChildSafely(new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = rect.Size,
            Color = TerrainFill,
        });
        AddStrip(holder, 0f, 0f, rect.Size.X, b);
        AddStrip(holder, 0f, rect.Size.Y - b, rect.Size.X, b);
        AddStrip(holder, 0f, 0f, b, rect.Size.Y);
        AddStrip(holder, rect.Size.X - b, 0f, b, rect.Size.Y);
        return holder;
    }

    private static void AddStrip(Control parent, float x, float y, float w, float h)
    {
        parent.AddChildSafely(new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = new Vector2(x, y),
            Size = new Vector2(Mathf.Max(1f, w), Mathf.Max(1f, h)),
            Color = TerrainEdge,
        });
    }

    private void AddSolidSilhouette()
    {
        var solids = room.Solids;
        var cols = solids.GetLength(0);
        var rows = solids.GetLength(1);
        var t = _tile;
        var b = EdgePx;

        for (var y = 0; y < rows; y++)
        {
            var x = 0;
            while (x < cols)
            {
                if (!solids[x, y] || IsFilledTile(x, y - 1))
                {
                    x++;
                    continue;
                }

                var start = x;
                while (x < cols && solids[x, y] && !IsFilledTile(x, y - 1))
                    x++;
                AddFill(new Rect2(start * t, y * t, (x - start) * t, b), TerrainEdge, "EdgeU");
            }

            x = 0;
            while (x < cols)
            {
                if (!solids[x, y] || IsFilledTile(x, y + 1))
                {
                    x++;
                    continue;
                }

                var start = x;
                while (x < cols && solids[x, y] && !IsFilledTile(x, y + 1))
                    x++;
                AddFill(new Rect2(start * t, (y + 1) * t - b, (x - start) * t, b), TerrainEdge, "EdgeD");
            }

            x = 0;
            while (x < cols)
            {
                if (!solids[x, y] || !IsFilledTile(x, y + 1))
                {
                    x++;
                    continue;
                }

                var start = x;
                while (x < cols && solids[x, y] && IsFilledTile(x, y + 1))
                    x++;
                AddFill(new Rect2(start * t, (y + 1) * t - 1f, (x - start) * t, 1f), TerrainSeam, "SeamH");
            }
        }

        for (var x = 0; x < cols; x++)
        {
            var y = 0;
            while (y < rows)
            {
                if (!solids[x, y] || IsFilledTile(x - 1, y))
                {
                    y++;
                    continue;
                }

                var start = y;
                while (y < rows && solids[x, y] && !IsFilledTile(x - 1, y))
                    y++;
                AddFill(new Rect2(x * t, start * t, b, (y - start) * t), TerrainEdge, "EdgeL");
            }

            y = 0;
            while (y < rows)
            {
                if (!solids[x, y] || IsFilledTile(x + 1, y))
                {
                    y++;
                    continue;
                }

                var start = y;
                while (y < rows && solids[x, y] && !IsFilledTile(x + 1, y))
                    y++;
                AddFill(new Rect2((x + 1) * t - b, start * t, b, (y - start) * t), TerrainEdge, "EdgeR");
            }

            y = 0;
            while (y < rows)
            {
                if (!solids[x, y] || !IsFilledTile(x + 1, y))
                {
                    y++;
                    continue;
                }

                var start = y;
                while (y < rows && solids[x, y] && IsFilledTile(x + 1, y))
                    y++;
                AddFill(new Rect2((x + 1) * t - 1f, start * t, 1f, (y - start) * t), TerrainSeam, "SeamV");
            }
        }
    }

    private bool HasSolidTile(int x, int y)
    {
        var solids = room.Solids;
        if (x < 0 || y < 0 || x >= solids.GetLength(0) || y >= solids.GetLength(1))
            return false;

        return solids[x, y];
    }

    /// <summary>实心图格，或 Exit block 占住的格子。贴在一起时按同一块地形收边。</summary>
    private bool IsFilledTile(int x, int y) =>
        HasSolidTile(x, y) || _exitTiles.Contains((x, y));

    internal Control AddFakeWallVisual(CelesteEntity entity, Rect2 rect)
    {
        var node = new Control
        {
            Name = $"Fake_{entity.Id}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = rect.Position,
            Size = rect.Size,
            ZIndex = 20,
        };
        root.AddChildSafely(node);
        node.AddChildSafely(new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = rect.Size,
            Color = TerrainFill,
        });
        var tileX = Mathf.RoundToInt(entity.X / 8f);
        var tileY = Mathf.RoundToInt(entity.Y / 8f);
        var tilesW = Mathf.Max(1, Mathf.RoundToInt(rect.Size.X / _tile));
        var tilesH = Mathf.Max(1, Mathf.RoundToInt(rect.Size.Y / _tile));
        AddMaskedEdges(node, tileX, tileY, tilesW, tilesH);
        return node;
    }

    private bool BlocksEdge(int x, int y) =>
        HasSolidTile(x, y) || _fakeTiles.Contains((x, y));

    private void AddMaskedEdges(Control parent, int tileX, int tileY, int tilesW, int tilesH)
    {
        var t = _tile;
        var b = EdgePx;
        for (var x = 0; x < tilesW; x++)
        {
            if (!BlocksEdge(tileX + x, tileY - 1))
                AddLocalFill(parent, new Rect2(x * t, 0f, t, b), TerrainEdge);
            else
                AddLocalFill(parent, new Rect2(x * t, 0f, t, 1f), TerrainSeam);

            if (!BlocksEdge(tileX + x, tileY + tilesH))
                AddLocalFill(parent, new Rect2(x * t, tilesH * t - b, t, b), TerrainEdge);
            else
                AddLocalFill(parent, new Rect2(x * t, tilesH * t - 1f, t, 1f), TerrainSeam);
        }

        for (var y = 0; y < tilesH; y++)
        {
            if (!BlocksEdge(tileX - 1, tileY + y))
                AddLocalFill(parent, new Rect2(0f, y * t, b, t), TerrainEdge);
            else
                AddLocalFill(parent, new Rect2(0f, y * t, 1f, t), TerrainSeam);

            if (!BlocksEdge(tileX + tilesW, tileY + y))
                AddLocalFill(parent, new Rect2(tilesW * t - b, y * t, b, t), TerrainEdge);
            else
                AddLocalFill(parent, new Rect2(tilesW * t - 1f, y * t, 1f, t), TerrainSeam);
        }
    }

    private static void AddLocalFill(Control parent, Rect2 rect, Color color)
    {
        parent.AddChildSafely(new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = rect.Position,
            Size = rect.Size,
            Color = color,
        });
    }

    private sealed class ExitGate
    {
        internal ExitGate(int id, Control node, Rect2 rect)
        {
            Id = id;
            Node = node;
            Rect = rect;
        }

        internal int Id { get; }

        internal Control Node { get; }

        internal Rect2 Rect { get; }

        internal bool Solid = true;

        internal float Alpha = 1f;

        internal List<ColorRect> Lips { get; } = [];
    }
}
