using BBT_STR.Combat;
using BBT_STR.Combat.Celeste;
using Godot;
using Blue = BBT_STR.Combat.DanmakuBlueSoulGameplay;
using Solids = BBT_STR.Combat.DanmakuParkourSolids;

// Coordinates exposed to the editor are local design pixels, measured at the feet.
// The simulation itself uses the standard x2.5 arena and 60 Hz input samples.
internal sealed class Course
{
    internal const float Scale = 2.5f, Dt = 1f / 60;
    private readonly SoulSimulation _sim = new();
    private readonly DanmakuSoul _soul = new();
    private readonly DanmakuArena _arena = new([]);
    private readonly DanmakuCelesteRoomHost _host = new();
    private readonly List<Vector2> _spinners = [];
    private readonly List<CelesteSpike> _spikes = [];
    private readonly List<(Rect2 Hit, int Dir)> _pads = [];
    private readonly List<Rect2> _barriers = [];
    private readonly List<Platform> _blocks = [];
    private readonly CelesteRoomProgress _progress;
    private readonly string? _next;
    private readonly Rect2? _finish;
    private Vector2 _camera;
    private DanmakuCelesteSeeker[] _birds = [];
    private BlockState[] _timers = [];
    internal readonly CelesteRoom Room;
    internal readonly Vector2 Start, Goal;
    internal readonly SortedSet<string> Omitted = new(StringComparer.Ordinal);
    internal int Frame { get; private set; }
    internal Vector2 Feet => _soul.Node.Position / Scale;
    internal bool Grounded => Solids.IsSolidBelow(_soul.Node.Position, _soul.GetMovementBoundsInNode(), 0.1f);
    internal int Drops { get; private set; }
    internal int Springs { get; private set; }

    internal record Platform(int Id, Rect2 Box, bool Falling, bool DashWall = false,
        bool CanDash = false, bool Permanent = false, bool ClimbFall = false);
    internal struct BlockState
    {
        internal float Timer, Offset;
        internal FallingPlatform Motion;
        internal int Phase;
        internal CrumbleState Crumble;
    }
    internal record Snapshot(object BlueState, Vector2 Position, Vector2 Camera, int Frame,
        BlockState[] Timers, DanmakuCelesteSeeker[] Birds, int Stomps, int Drops, int Springs, bool Ground);

    internal Course(CelesteMap map, CelesteRoom room, Vector2? start, Vector2? goal, string? next)
    {
        Room = room;
        _progress = new(map);
        _progress.EnterRoom(room.Name);
        Start = start ?? (room.FirstPlayer() is { } p ? new(p.X, p.Y)
            : throw new ArgumentException("No spawn. Supply --start x,y."));
        _arena.Souls = [_soul];
        if (goal != null)
        {
            _finish = new Rect2(goal.Value - new Vector2(4, 4), new Vector2(8, 8));
            Goal = goal.Value;
        }
        else if (next == null && room.Triggers.FirstOrDefault(e =>
                     e.Name.Contains("completeArea", StringComparison.OrdinalIgnoreCase)) is { } area)
        {
            _finish = new Rect2(area.X, area.Y, area.Width, area.Height);
            Goal = _finish.Value.GetCenter();
        }
        else
        {
            _next = next ?? map.Rooms.SkipWhile(r => r != room).Skip(1).FirstOrDefault()?.Name;
            var target = map.Rooms.FirstOrDefault(r => r.Name == _next && r != room)
                ?? throw new ArgumentException("No next room. Supply --goal x,y or --to NAME.");
            Goal = BorderTarget(room, target);
        }
        foreach (var e in room.Entities)
        {
            var a = new Vector2(e.X, e.Y) * Scale;
            var w = Math.Max(8, e.Width) * Scale;
            var h = Math.Max(8, e.Height) * Scale;
            var d = 3 * Scale;
            switch (e.Name)
            {
                case "player" or "jumpThru" or "fakeWall" or "strawberry" or "seeker" or "exitBlock" or "blockField": break;
                case "dashBlock":
                    _blocks.Add(new(e.Id, new(a, new(w, h)), false, true,
                        e.Raw.AttrBool("canDash", true), e.Raw.AttrBool("permanent", true)));
                    break;
                case "seekerBarrier": _barriers.Add(new(a, new(w, h))); break;
                case "crumbleBlock" or "fallingBlock":
                    _blocks.Add(new(e.Id, new(a, new(w, h)), e.Name == "fallingBlock",
                        ClimbFall: e.Raw.AttrBool("climbFall", true))); break;
                case "spinner":
                    _spinners.Add(a);
                    _host.Blockers.Add(new(a - Vector2.One * 6 * Scale, Vector2.One * 12 * Scale));
                    break;
                case "spikesUp": Spike(new(a - new Vector2(0, d), new(w, d)), DanmakuCelesteSpikeDir.Up); break;
                case "spikesDown": Spike(new(a, new(w, d)), DanmakuCelesteSpikeDir.Down); break;
                case "spikesLeft": Spike(new(a - new Vector2(d, 0), new(d, h)), DanmakuCelesteSpikeDir.Left); break;
                case "spikesRight": Spike(new(a, new(d, h)), DanmakuCelesteSpikeDir.Right); break;
                case "spring" or "wallSpringLeft" or "wallSpringRight":
                    if (!e.Raw.AttrBool("playerCanUse", true)) break;
                    int dir = e.Name == "spring" ? 0 : e.Name == "wallSpringLeft" ? 1 : -1;
                    _pads.Add((dir == 0 ? new(a + new Vector2(-8, -6) * Scale, new Vector2(16, 6) * Scale)
                        : new(a + new Vector2(dir > 0 ? 0 : -6, -8) * Scale, new Vector2(6, 16) * Scale), dir));
                    break;
                default: Omitted.Add(e.Name); break;
            }
        }
        foreach (var t in room.Triggers.Where(t => !t.Name.Contains("completeArea", StringComparison.OrdinalIgnoreCase)))
            Omitted.Add(t.Name);
        void Spike(Rect2 r, DanmakuCelesteSpikeDir dir)
        {
            _spikes.Add(new(r, dir));
            if (dir != DanmakuCelesteSpikeDir.Down) _host.Blockers.Add(r);
        }
    }

    private static Vector2 BorderTarget(CelesteRoom r, CelesteRoom target)
    {
        // Use the widest common opening for guidance only. Actual completion
        // requires crossing into the requested neighbour, not touching this point.
        var runs = new List<(Vector2 Mid, int Width)>();
        foreach (var dir in new[] { Vector2.Right, Vector2.Left, Vector2.Down, Vector2.Up })
        {
            var vertical = dir.X == 0;
            var begin = r.Bounds.GetCenter() + dir * r.Bounds.Size / 2 - r.Origin;
            var tangent = vertical ? Vector2.Right : Vector2.Down;
            int n = vertical ? r.TileColumns : r.TileRows;
            begin += tangent * (4 - n * 4);
            var count = 0;
            for (int i = 0; i <= n; i++)
            {
                Vector2 pos = begin + i * 8 * tangent;
                if (i < n && Open(r, pos - dir * 4) && Open(target, r.Origin + pos + dir * 4 - target.Origin))
                    count++;
                else if (count != 0)
                {
                    runs.Add((pos - tangent * (4 * (count + 1)), count));
                    count = 0;
                }
            }
        }
        if (runs.Count == 0) throw new ArgumentException("No shared opening. Select --to or --goal.");
        return runs.MaxBy(x => x.Width).Mid;
        static bool Open(CelesteRoom r, Vector2 p) => p.X >= 0 && p.Y >= 0 &&
            p.X < r.TileColumns * 8 && p.Y < r.TileRows * 8 && !r.Solids[(int)p.X / 8, (int)p.Y / 8];
    }

    internal SoulSimulation.Scope Enter() => _sim.Enter();
    internal void Reset()
    {
        DanmakuCelesteRoomHost.Active = _host;
        Blue.Reset();
        Blue.SetWorldScale(Scale);
        Blue.IgnoreArenaBounds = true;
        Blue.SetMaxDashes(1);
        DanmakuBlueSoulSounds.Stomps = Drops = Springs = Frame = 0;
        _soul.SetPhysicsDucking(false);
        _soul.SetMovementFeet(Start * Scale);
        Solids.Clear();
        foreach (var spike in _spikes) Solids.RegisterSpike(spike);
        foreach (var rect in CelesteMap.MeshSolids(Room.Solids, 8 * Scale)) Solids.Add(rect);
        foreach (var e in Room.Entities.Where(e => e.Name is "jumpThru" or "exitBlock"))
        {
            var box = new Rect2(e.X * Scale, e.Y * Scale, Math.Max(8, e.Width) * Scale, Math.Max(8, e.Height) * Scale);
            if (e.Name == "jumpThru") Solids.AddJumpThru(box);
            else if (!box.Intersects(_soul.GetMovementWorldRect())) Solids.Add(box);
            else Omitted.Add("exitBlock@spawn");
        }
        _timers = new BlockState[_blocks.Count];
        SyncBlocks();
        if (Solids.IntersectsBlocking(_soul.GetMovementWorldRect()))
            throw new ArgumentException("Spawn inside solid. Check --start (feet in room pixels).");
        _birds = Room.Entities.Where(e => e.Name == "seeker").Select(e =>
            LabCopies.Spawn(new(e.X, e.Y), e.Nodes, Scale, Room.Width, Room.Height, _barriers)).ToArray();
        _camera = CameraTarget();
    }

    internal Snapshot Save() => new(_sim.SaveBlue(), _soul.Node.Position, _camera, Frame,
        _timers, _birds, DanmakuBlueSoulSounds.Stomps, Drops, Springs, Grounded);

    internal void Restore(Snapshot state)
    {
        _sim.LoadBlue(state.BlueState);
        _soul.Node.Position = state.Position;
        _camera = state.Camera;
        Frame = state.Frame;
        _timers = [..state.Timers];
        _birds = Array.ConvertAll(state.Birds, LabCopies.Fork);
        DanmakuBlueSoulSounds.Stomps = state.Stomps;
        Drops = state.Drops;
        Springs = state.Springs;
        SyncBlocks();
    }

    private void SyncBlocks()
    {
        for (int i = 0; i < _blocks.Count; i++)
        {
            var b = _blocks[i];
            var timer = _timers[i];
            if (timer.Phase >= 2) Solids.RemoveDynamic(b.Id);
            else if (b.CanDash) Solids.SetDashWall(b.Id, b.Box);
            else Solids.SetDynamic(b.Id, new(b.Box.Position + Vector2.Down * timer.Offset, b.Box.Size));
        }
    }

    private void UpdateBlocks(Rect2 body)
    {
        if (_blocks.Count == 0) return;
        while (Solids.TakeDashImpact(out var id))
        {
            int index = _blocks.FindIndex(block => block.Id == id && block.CanDash);
            _timers[index] = new BlockState { Phase = 2 };
        }
        int grip = Blue.IsClimbing ? Blue.Facing : 0;
        for (int i = 0; i < _blocks.Count; i++)
        {
            var b = _blocks[i];
            ref var t = ref _timers[i];
            if (b.DashWall)
            {
                if (!b.Permanent && t.Phase == 2 && (t.Timer += Dt) >= 0.8f && !body.Intersects(b.Box))
                    t = default;
                continue;
            }
            if (b.Falling)
            {
                if (t.Phase == 2) continue;
                var now = new Rect2(b.Box.Position + Vector2.Down * t.Offset, b.Box.Size);
                t.Offset += t.Motion.Advance(b.Id, now, b.ClimbFall, _soul, Scale, Dt);
                body = _soul.GetMovementWorldRect();
                if (b.Box.Position.Y + t.Offset > (Room.Height + 16) * Scale) t.Phase = 2;
                continue;
            }
            bool missing = t.Crumble.Missing;
            bool obstructed = false;
            if (t.Crumble.CheckingReturn(Dt))
            {
                var area = CrumbleState.Interior(b.Box, Scale);
                obstructed = Solids.IntersectsBlocking(area) || _birds.Any(bird => bird.PhysicsWorld.Intersects(area));
            }
            t.Crumble.Advance(Dt, b.Box, body, Scale, grip, obstructed);
            if (!missing && t.Crumble.Missing) Drops++;
            t.Phase = t.Crumble.Missing ? 2 : 0;
        }
        SyncBlocks();
    }

    private Vector2 CameraTarget()
    {
        var p = _soul.GetTrailSampleCenter() / Scale - new Vector2(160, 90);
        return new(Room.Width <= 320 ? (Room.Width - 320) / 2f : Math.Clamp(p.X, 0, Room.Width - 320),
            Room.Height <= 180 ? (Room.Height - 180) / 2f : Math.Clamp(p.Y, 0, Room.Height - 180));
    }

    private void Spring()
    {
        var body = _soul.GetMovementWorldRect();
        foreach (var (pad, dir) in _pads)
        {
            if (!pad.Intersects(body)) continue;
            if (dir == 0)
            {
                if (Blue.PhysicsSpeed.Y < 0) continue;
                _soul.Node.Position = new(_soul.Node.Position.X, pad.Position.Y);
                Blue.SuperBounce();
            }
            else
            {
                if (!Blue.SideBounce(dir)) continue;
                _soul.Node.Position += new Vector2(dir > 0 ? pad.End.X - body.Position.X : pad.Position.X - body.End.X,
                    Mathf.Clamp(pad.GetCenter().Y - body.End.Y, -4 * Scale, 4 * Scale));
            }
            Springs++;
            return;
        }
    }

    internal string? Hazard(Rect2 hurt)
    {
        foreach (var spike in _spikes)
            if (spike.Box.Intersects(hurt) && spike.FacesMotion(Blue.PhysicsSpeed, hurt.End.Y)) return "spike";
        foreach (var p in _spinners)
        {
            if (Math.Abs(p.X - hurt.Position.X) > 17 * Scale) continue;
            var closest = p.Clamp(hurt.Position, hurt.End);
            if (p.DistanceSquaredTo(closest) <= 36 * Scale * Scale ||
                new Rect2(p - new Vector2(8, 3) * Scale, new Vector2(16, 4) * Scale).Intersects(hurt))
                return "spinner";
        }
        return null;
    }

    internal float[][] BirdPositions() => _birds.Select(s => s.PhysicsWorld.GetCenter() / Scale)
        .Select(p => new[] { p.X, p.Y }).ToArray();
    internal float[] PlatformOffsets() => _timers.Select(t => t.Phase >= 2 ? -1 : t.Offset / Scale).ToArray();

    // Strict contact-free run. Even a contact during invulnerability ends a trial.
    internal string? Step(string keys)
    {
        DanmakuInput.Direction = new Vector2(keys.Contains('R') ? 1 : keys.Contains('L') ? -1 : 0,
            keys.Contains('U') ? -1 : keys.Contains('D') ? 1 : 0).Normalized();
        DanmakuInput.Jump = keys.Contains('J');
        DanmakuInput.Dash = keys.Contains('X');
        DanmakuInput.Grab = keys.Contains('G');
        Blue.Tick(_soul, Dt);
        Frame++;
        var body = _soul.GetMovementWorldRect();
        if (_finish is { } f && body.Intersects(new Rect2(f.Position * Scale, f.Size * Scale))) return "goal";
        UpdateBlocks(body);
        _camera = _camera.Lerp(CameraTarget(), 1 - Mathf.Pow(0.01f, Dt));
        bool hit = false;
        foreach (var bird in _birds)
        {
            bird.Tick(Dt, _arena, new Rect2(_camera.Round(), new(320, 180)));
            hit |= bird.WantsKill;
        }
        Spring();
        var center = _soul.GetTrailSampleCenter() / Scale;
        var over = Math.Max(Math.Max(-center.X, center.X - Room.Width), Math.Max(-center.Y, center.Y - Room.Height));
        if (Frame >= 30 && over > 8 / Scale && _next != null &&
            _progress.TryResolveExit(Room, Room.Origin + center, out var r, out _) && r.Name == _next) return "goal";
        if (over > 8 / Scale) return "outside";
        return Hazard(_soul.GetHurtboxWorldRect()) ?? (hit ? "bird" : null);
    }
}
