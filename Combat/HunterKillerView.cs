using BBT_STR.Combat.Celeste;
using BBT_STR.Combat.Patterns;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>Draw in map pixels. The board and the room ledger use separate transforms.</summary>
internal sealed partial class HunterKillerView
{
    private static readonly Color Ink = new("090c18"), Mint = new("6debc3"), Gold = new("ffce68"),
        Rust = new("ed593b"), White = new("fff4ce"), Lavender = new("dca4ff"), Ice = new("76caff");
    private static readonly Color[] Accents =
    [
        new("79e8c1"), new("f3bd69"), new("86dfee"), new("b99bff"), new("aed877"), new("ff966a"),
    ];
    private readonly HunterKillerMaze _map = HunterKillerMaze.Map;
    private readonly DanmakuArena _arena;
    private readonly Control _root;
    private readonly ICombatState _combat;
    private readonly float _scale;
    private readonly ulong _me;
    private readonly Node2D _land = Layer("HiveTerrain", 1);
    private readonly Node2D _action = Layer("HivePursuit", 7);
    private readonly Node2D _hud = Layer("HiveMap", 25);
    private static readonly Lazy<Font> Font = new(Events.ProphecyTypography.Create);
    private readonly string[] _titles = Enumerable.Range(0, 6).Select(i => Text(((char)('A' + i)).ToString())).ToArray();
    private readonly string[] _moves = [Text("goop"), Text("bite"), Text("puncture")];
    private readonly string _stunned = Text("stunned"), _dodge = Text("dodge"), _lock = Text("locked"), _stomp = Text("stomp");
    private readonly string _keys;
    private readonly Dictionary<ulong, int> _numbers = [];
    private IReadOnlyDictionary<ulong, HunterSeat> _seats = new Dictionary<ulong, HunterSeat>();
    private HunterFrame _frame;
    private int _move, _room = -1, _facing = -1;
    private bool _solid;
    private int _warnedDoor = -1;
    private Vector2 Origin => HunterKillerMaze.Origin(_room);
    private Color Accent => Accents[_room];
    private float Time => _frame.Tick / 30f;

    internal HunterKillerView(DanmakuArena arena, Control root, ICombatState combat, float scale, ulong me)
    {
        _arena = arena;
        _root = root;
        _combat = combat;
        _me = me;
        _scale = scale;
        for (var i = 0; i < combat.Players.Count; i++)
            _numbers[combat.Players[i].NetId] = i + 1;
        var input = DanmakuInput.GetSettings();
        string Hint(string name, List<string> keys) => DanmakuArenaHost.TouchPad == null
            ? $"{DanmakuKeycap.Caption(keys)} {Text(name)}" : Text(name);
        _keys = $"{Hint("jump", input.Jump)}   {Hint("dash", input.Dash)}   {Hint("grab", input.Grab)}";
    }

    private static string Text(string key) => StrLocalization.Ui("UI.hunt." + key, key);
    private static Node2D Layer(string name, int z) => new() { Name = name, ZIndex = z };

    internal void Build()
    {
        _land.Scale = _action.Scale = Vector2.One * _scale;
        _land.Draw += DrawTerrain;
        _action.Draw += DrawAction;
        _root.AddChildSafely(_land);
        _root.AddChildSafely(_action);
        _hud.Scale = Vector2.One * (_arena.OuterSize.X / 824f);
        _hud.Position = new Vector2(0, -78f * _hud.Scale.Y);
        _hud.Draw += DrawHud;
        _arena.Node.AddChildSafely(_hud);
        // Place the first chamber before the opening wipe.
        _frame = HunterFrame.Start(_map.Hunter);
        _move = HunterKillerChase.Goop;
        ChangeRoom(0);
    }

    internal void Dispose()
    {
        if (GodotObject.IsInstanceValid(_hud))
        {
            _hud.Visible = false;
            _hud.QueueFree();
        }
    }

    private void ChangeRoom(int room)
    {
        _room = room;
        _warnedDoor = -1;
        _action.Position = _land.Position = Origin * _scale;
        _land.QueueRedraw();
    }

    internal void Render(HunterFrame frame, int move, IReadOnlyDictionary<ulong, HunterSeat> seats, int room, bool solid)
    {
        if (_room != room) ChangeRoom(room);
        if (Math.Abs(frame.Position.X - _frame.Position.X) > 0.1f)
            _facing = Math.Sign(frame.Position.X - _frame.Position.X);
        if (frame.Warning && Math.Abs(frame.Aim.X - frame.Position.X) > 0.1f)
            _facing = Math.Sign(frame.Aim.X - frame.Position.X);
        if (room == 1 && frame.BridgeAge is >= 0 and < HunterFrame.Shake && _frame.BridgeAge < 0)
            DanmakuBlueSoulSounds.PlayCrumble();
        if (frame.Room == room && frame.Stage == HunterStage.Locked && _frame.Stage != frame.Stage)
            DanmakuCombatSounds.PlayAlert();
        _frame = frame;
        _move = move;
        _solid = solid;
        _seats = seats;
        var warning = -1;
        foreach (var door in _map.Doors)
        {
            if (!Danger(door)) continue;
            warning = door.Other(room);
            if (warning != _warnedDoor) SoundAtDoor(door.Center - Origin);
            break;
        }
        _warnedDoor = warning;
        _action.QueueRedraw();
        _hud.QueueRedraw();
    }

    private bool Danger(HunterKillerMaze.Door door)
    {
        var neighbor = door.Other(_room);
        if (neighbor < 0 || _frame.Stage == HunterStage.Stunned) return false;
        if (_frame.Arriving && _frame.Room == _room && _frame.PreviousRoom == neighbor) return true;
        if (_frame.Room != neighbor) return false;
        // Early on both approaches. The map never discloses the hunter's position inside a different room.
        return _frame.Position.DistanceSquaredTo(door.Center) < 80f * 80f
            || (_seats.TryGetValue(_me, out var local) && local.Center.DistanceSquaredTo(door.Center) < 86f * 86f);
    }

    private void SoundAtDoor(Vector2 point)
    {
        var gain = DanmakuCombatSounds.GetEffectiveSfxVolume();
        if (gain <= 0.001f) return;
        var audio = new AudioStreamPlayer2D
        {
            Name = "HuntEntry",
            Stream = GD.Load<AudioStreamWav>("res://BBT_STR/audios/sounds/alert.wav"),
            VolumeDb = Mathf.LinearToDb(gain * 0.65f),
            PitchScale = point.Y < 1 ? 1.25f : point.Y > 191 ? 0.74f : 0.94f,
            PanningStrength = 2.4f, MaxDistance = 3600,
            Position = _arena.Interior.Position + point * _scale,
        };
        _arena.Node.AddChildSafely(audio);
        audio.Finished += audio.QueueFree;
        audio.Play();
    }

    private void DrawHud()
    {
        if (_room < 0) return;
        var n = _hud;
        // A narrow rim leaves the door markers distinct from the green combat frame.
        var outer = _arena.OuterSize / _hud.Scale.X;
        var rim = DanmakuArena.FrameBorderWidth / _hud.Scale.X;
        var box = new Rect2(0, 78, outer.X, outer.Y);
        n.DrawRect(box.Grow(-rim * 0.5f), Ink, false, rim + 0.8f);
        n.DrawRect(box.Grow(-3), Accent.Darkened(0.26f), false, 2f);
        foreach (var door in _map.Doors)
        {
            var next = door.Other(_room);
            if (next < 0) continue;
            var normal = (HunterKillerMaze.Origin(next) - Origin).Normalized();
            var d = normal.Orthogonal();
            var c = new Vector2(rim, 78 + rim) + (door.Center - Origin) * (_scale / _hud.Scale.X) + normal * (rim / 2);
            n.DrawLine(c - d * 22, c + d * 22, Danger(door) ? Rust : Mint, rim * 0.7f);
        }
        var length = HunterKillerChase.Length(_move);
        var left = Math.Max(0, length - _frame.Tick);
        var danger = _frame.Room == _room && _frame.Stage is HunterStage.Locked or HunterStage.Strike;
        var line = danger ? Rust : Accent;
        n.DrawRect(new Rect2(0, 0, 824, 74), new Color("060812f8"));
        n.DrawRect(new Rect2(0, 0, 5, 74), line);
        n.DrawRect(new Rect2(5, 71, 819, 3), new Color("283142"));
        n.DrawRect(new Rect2(5, 71, 819f * left / length, 3), line);
        Label(n, new(18, 33), $"{(char)('A' + _room)}  {_titles[_room]}", 32, Accent, 268);
        var status = _frame.Room != _room ? _stomp : _frame.Stage switch
        {
            HunterStage.Stunned => _stunned,
            HunterStage.Locked => _lock,
            HunterStage.Strike => _dodge,
            _ => _stomp,
        };
        Label(n, new(18, 58), _keys, 17, new Color("b7c9d4"), 268);
        n.DrawLine(new Vector2(294, 12), new Vector2(294, 58), new Color("344553"), 2f);
        Label(n, new(310, 31), _moves[_move - HunterKillerChase.Goop], 24, White, 184);
        Label(n, new(310, 58), status, 18, danger ? Gold : Mint, 184);
        Label(n, new(505, 47), $"{(left + 29) / 30:00}", 44, left <= 60 ? Gold : White);
        for (var i = 0; i < 6; i++)
        {
            var p = new Vector2(580 + i % 3 * 80, 5 + i / 3 * 33);
            var cell = new Rect2(p, new Vector2(74, 27));
            if (i % 3 < 2) n.DrawLine(p + new Vector2(74, 13), p + new Vector2(80, 13), new Color("6b8286"), 2);
            if (i < 3) n.DrawLine(p + new Vector2(37, 27), p + new Vector2(37, 33), new Color("6b8286"), 2);
            n.DrawRect(cell, i == _room ? new Color("16403f") : new Color("151e2b"));
            var hunter = _frame.Room == i;
            n.DrawRect(cell, hunter ? Rust : i == _room ? Accent : new Color("374454"), false, 1.8f);
            Label(n, p + new Vector2(5, 20), ((char)('A' + i)).ToString(), 18, i == _room ? Accent : new Color("8da6af"));
            if (hunter) n.DrawColoredPolygon([p + new Vector2(64, 0), p + new Vector2(74, 0), p + new Vector2(74, 10)], Rust);
            var x = 21;
            foreach (var player in _combat.Players)
            {
                var id = player.NetId;
                if (!player.Creature.IsAlive || !_seats.TryGetValue(id, out var seat) || seat.Room != i) continue;
                var chased = _frame.Target == id;
                var center = p + new Vector2(x, 20);
                Label(n, center, _numbers[id].ToString(), 18, id == _me ? Ice : White);
                if (chased) n.DrawRect(new Rect2(center.X - 1, center.Y + 2, 11, 2), Rust);
                x += 12;
            }
        }
    }

    private static void Label(Node2D layer, Vector2 at, string text, int size, Color color, float maxWidth = -1)
    {
        if (maxWidth > 0)
        {
            var width = Font.Value.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
            if (width > maxWidth) size = Math.Max(12, (int)(size * maxWidth / width));
        }
        layer.DrawString(Font.Value, at, text, HorizontalAlignment.Left, maxWidth, size, color);
    }

    private void DrawTerrain()
    {
        if (_room < 0) return;
        var n = _land;
        var accent = Accent;
        var origin = Origin;
        var dark = Ink.Lerp(accent, 0.045f);
        n.DrawRect(new Rect2(Vector2.Zero, HunterKillerMaze.RoomSize), dark);
        // Recessed cells and empty shells. Deterministic detail stays quieter than the walkable edges.
        for (int row = 0; row <= 9; row++)
        for (int col = 0; col <= 14; col++)
        {
            var v = (row * 131 + col * 67 + _room * 13) % 17;
            if (v > 10) continue;
            var center = new Vector2(col * 24 + row % 2 * 12, row * 21);
            var hue = dark.Lerp(accent, 0.03f + v * 0.004f);
            Hex(n, center, 12, hue);
            if (v < 4)
            {
                n.DrawCircle(center, 5, hue);
                n.DrawCircle(center + new Vector2(-1, 1), 3.8f, dark);
            }
        }
        var ox = (int)origin.X / 8;
        var oy = (int)origin.Y / 8;
        var tiles = _map.World.Solids;
        bool Open(int x, int y) => x is >= 0 and < 120 && y is >= 0 and < 48 && !tiles[x, y];
        for (var j = 0; j < 24; j++)
        for (var i = 0; i < 40; i++)
        {
            var x = ox + i;
            var y = oy + j;
            if (!tiles[x, y]) continue;
            var p = new Vector2(i * 8, j * 8);
            var shade = (x * 13 + y * 31 + x * y) % 11;
            var stone = new Color("121929").Lerp(accent, 0.06f + shade * 0.004f);
            n.DrawRect(new Rect2(p, new Vector2(8, 8)), stone);
            if (shade < 3)
                n.DrawLine(p + new Vector2(2, 6), p + new Vector2(6, 2), stone.Lerp(accent, 0.15f), 1);
            if (Open(x, y - 1))
            {
                n.DrawRect(new Rect2(p, new Vector2(8, 3)), Ink.Lerp(accent, 0.46f));
                n.DrawRect(new Rect2(p, new Vector2(8, 1.6f)), accent);
                if (shade % 4 == 0) n.DrawRect(new Rect2(p + new Vector2(3, 3), new Vector2(1, 2)), accent.Darkened(0.45f));
            }
            if (Open(x - 1, y)) n.DrawRect(new Rect2(p, new Vector2(1.5f, 8)), accent.Darkened(0.22f));
            if (Open(x + 1, y)) n.DrawRect(new Rect2(p + new Vector2(6.5f, 0), new Vector2(1.5f, 8)), accent.Darkened(0.22f));
            if (!Open(x, y + 1)) continue;
            n.DrawRect(new Rect2(p + new Vector2(0, 6.5f), new Vector2(8, 1.5f)), accent.Darkened(0.36f));
            if (j > 5 || shade > 3) continue;
            var drop = p + new Vector2(3, 8);
            var tip = drop + Vector2.Down * (4 + shade * 2);
            n.DrawLine(drop, tip, accent.Darkened(0.67f), 0.6f);
            n.DrawCircle(tip, 1.1f, accent.Darkened(0.43f));
        }
        foreach (var e in _map.World.Entities)
        {
            var start = new Vector2(e.X, e.Y);
            if (e.Name != "jumpThru" || HunterKillerMaze.Room(start) != _room) continue;
            start -= origin;
            n.DrawLine(start, start + Vector2.Right * e.Width, accent.Lightened(0.28f), 1.25f);
            for (int i = 2; i < e.Width; i += 5)
                n.DrawLine(start + new Vector2(i, 1), start + new Vector2(i - 1, 3), accent.Darkened(0.31f), 1);
        }
    }

    private static void Hex(Node2D n, Vector2 center, float radius, Color color)
    {
        var last = center + Vector2.Up * radius;
        for (var i = 1; i <= 6; i++)
        {
            var next = center + Vector2.Up.Rotated(i * Mathf.Tau / 6) * radius;
            n.DrawLine(last, next, color, 0.8f);
            last = next;
        }
    }
}
