using System.Runtime.CompilerServices;
using BBT_STR.Combat.Celeste;
using BBT_STR.Combat.Patterns;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat;

/// <summary>Lifetime is one enemy action. Only the committed landing positions and shared props span turns.</summary>
internal sealed class HunterKillerArena
{
    private sealed class Progress
    {
        internal HunterFrame Last = HunterFrame.Start(HunterKillerMaze.Map.Hunter);
        internal readonly Dictionary<ulong, HunterSeat> Landings = [];
    }

    private static readonly ConditionalWeakTable<ICombatState, Progress> Runs = new();
    private readonly DanmakuArena _arena;
    private readonly Control _root;
    private readonly ICombatState _combat;
    private readonly float _scale;
    private readonly HunterKillerMaze _map = HunterKillerMaze.Map;
    private readonly Progress _progress;
    private readonly Dictionary<ulong, HunterSeat> _seats = [];
    private readonly HashSet<ulong> _ready = [], _finished = [];
    private readonly List<HunterSeat> _living = [];
    private readonly List<Task> _hits = [];
    private readonly HunterFrame[] _history = new HunterFrame[32];
    private readonly DanmakuNetworkPhaseId _phase;
    private readonly HunterKillerSync.Inbox _mail;
    private readonly HunterKillerView _view;
    private readonly ulong _me;
    private readonly bool _online, _guest;
    private Rect2 _lastBody;
    private bool _bridgeTouched, _stomp, _standingOnBridge, _bridgeSolid;
    private int _stompUntil, _warnedWave = -1, _warnedRoom = -1, _resolved;
    private float _motionDue, _warning;
    private int _move;
    private HunterSeat _local;
    private bool _disposed;

    internal HunterFrame Frame { get; private set; }
    internal int CameraRoom => _arena.LocalSoul is { ParticipatesInDanmaku: true } soul
        && GodotObject.IsInstanceValid(soul.Node)
        ? HunterKillerMaze.Room(soul.GetTrailSampleCenter() / _scale) : Frame.Room;
    internal IReadOnlyDictionary<ulong, HunterSeat> Seats => _seats;

    internal HunterKillerArena(DanmakuArena arena, Control root, ICombatState combat, float scale)
    {
        _arena = arena;
        _root = root;
        _combat = combat;
        _scale = scale;
        _progress = Runs.GetOrCreateValue(combat);
        Frame = _progress.Last.NextTurn();
        _history[0] = Frame;
        _me = LocalContext.GetMe(combat)?.NetId ?? HunterFrame.Nobody;
        foreach (var p in combat.Players)
            _seats[p.NetId] = _progress.Landings.GetValueOrDefault(p.NetId, new HunterSeat(p.NetId, 0, 0, 0, _map.Spawn));
        _local = _seats.GetValueOrDefault(_me);
        HunterKillerSync.EnsureNetHandlerRegistered();
        _online = HunterKillerSync.Online;
        _guest = HunterKillerSync.Guest;
        _phase = DanmakuNetworkPhase.Current?.Id ?? default;
        _mail = HunterKillerSync.For(_phase);
        _view = new HunterKillerView(arena, root, combat, scale, _me);
    }

    internal void BuildTerrain()
    {
        foreach (var rect in CelesteMap.MeshSolids(_map.World.Solids, 8f * _scale))
            DanmakuParkourSolids.Add(rect);
        ApplyBridge();
        _view.Build();
        var opening = DanmakuPhase.WorkOpenConfig?.HunterMove ?? HunterKillerChase.Goop;
        _view.Render(Frame, opening, _seats, _local.Room, _bridgeSolid);
    }

    internal Vector2 StartPosition(ulong netId) =>
        _seats.TryGetValue(netId, out var seat) ? seat.Center : _map.Spawn;

    internal bool InCameraRoom(DanmakuSoul soul) => soul.BoundPlayerNetId is ulong id
        && _seats.TryGetValue(id, out var seat) && seat.Room == CameraRoom;

    internal async Task RunAsync(DanmakuCelesteRoomHost host, MonsterModel enemy, int move, int damage)
    {
        _move = move;
        var chase = new HunterKillerChase(_map, move, Frame);
        var length = chase.Duration;
        var elapsed = 0f;
        var backlog = 0f;
        var waiting = 0f;
        var started = !_online;
        Report(HunterUpdate.Ready);
        _view.Render(Frame, move, _seats, CameraRoom, _bridgeSolid);
        while (Frame.Tick < length && enemy.Creature.IsAlive)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            // A local dash freeze must not stop a remote team's clock.
            var dt = _online ? await DanmakuFrameWait.NextClampedProcessDeltaAsync() : await DanmakuFrameWait.NextClampedDeltaAsync();
            DanmakuPhase.ThrowIfWorkCancelled();
            if (_disposed || DanmakuCelesteRoomHost.Active != host || !enemy.Creature.IsAlive) return;
            if (_online && (!HunterKillerSync.Online || DanmakuNetworkPhase.Current?.Id != _phase)) return;

            elapsed += dt;
            host.TickHuntTerrain(_arena, dt);
            ReadLocal(dt);
            if (!_guest)
            {
                DrainReports();
                if (!started && (AllLiving(_ready) || elapsed > 2f))
                {
                    Publish(false);
                    started = true;
                }
            }
            else if (!started && _mail.Frames.TryPeek(out var first) && first.Frame.Tick == 0)
            {
                Accept(_mail.Frames.Dequeue());
                started = true;
            }
            if (!started)
            {
                if (elapsed > 8) throw new TimeoutException("Missing start of Hunter Killer pursuit.");
                continue;
            }

            var previous = Frame;
            backlog = Math.Min(2f, backlog + dt * 30f * (_guest && _mail.Frames.Count > 5 ? 1.08f : 1f));
            while (backlog >= 1f && Frame.Tick < length)
            {
                if (_guest)
                {
                    if (!_mail.Frames.TryDequeue(out var snapshot)) break;
                    Accept(snapshot);
                }
                else
                {
                    _living.Clear();
                    foreach (var p in _combat.Players)
                        if (p.Creature.IsAlive) _living.Add(_seats[p.NetId]);
                    if (_living.Count == 0) return;
                    Frame = chase.Advance(_living, _stomp, _bridgeTouched);
                    _history[Frame.Tick % _history.Length] = Frame;
                    _stomp = _bridgeTouched = false;
                    if (_online) Publish(false);
                }
                backlog -= 1f;
                ApplyBridge();
                CheckAttack(enemy, damage);
            }
            waiting = previous.Tick == Frame.Tick ? waiting + dt : 0;
            if (waiting > 8f) throw new TimeoutException("Hunter Killer host stopped sending frames.");
            if (!_bridgeSolid && Frame.HasBridge) ApplyBridge();
            _view.Render(Frame, move, _seats, CameraRoom, _bridgeSolid);
        }
        if (_disposed || !enemy.Creature.IsAlive) return;
        _arena.SetSoulsInputEnabled(false);
        Report(HunterUpdate.Finish);
        if (_hits.Count > 0) await Task.WhenAll(_hits);
        if (_online) await FinishTogetherAsync();
        DanmakuPhase.ThrowIfWorkCancelled();
        if (_disposed) return;
        _progress.Last = Frame;
        foreach (var pair in _seats) _progress.Landings[pair.Key] = pair.Value;
    }

    private bool AllLiving(HashSet<ulong> reports) =>
        _combat.Players.All(p => !p.Creature.IsAlive || reports.Contains(p.NetId));

    private async Task FinishTogetherAsync()
    {
        // Remain inside the network phase until the host freezes all four landing positions.
        var elapsed = 0f;
        while (HunterKillerSync.Online && DanmakuNetworkPhase.Current?.Id == _phase)
        {
            if (!_guest)
            {
                DrainReports();
                if (AllLiving(_finished) || elapsed > 2.5f)
                {
                    Publish(true);
                    return;
                }
            }
            else if (_mail.Frames.TryDequeue(out var final) && final.Commit)
            {
                Accept(final);
                return;
            }
            if (elapsed > 8f) throw new TimeoutException("Missing Hunter Killer landings.");
            elapsed += await DanmakuFrameWait.NextClampedProcessDeltaAsync();
            DanmakuPhase.ThrowIfWorkCancelled();
        }
    }

    private void Publish(bool commit) =>
        HunterKillerSync.Send(new HunterWorldMessage(_phase, _move, Frame, [.. _seats.Values], commit));

    private void Accept(HunterWorldMessage snapshot)
    {
        if (snapshot.Move != _move || snapshot.Frame.Tick < Frame.Tick) return;
        Frame = snapshot.Frame;
        foreach (var seat in snapshot.Seats)
        {
            if (seat.Player == _me && !snapshot.Commit) continue;
            UpdateSeat(seat);
        }
    }

    private void UpdateSeat(HunterSeat seat)
    {
        var before = _seats[seat.Player];
        _seats[seat.Player] = seat;
        if (seat.Player == _me || _arena.TryGetSoulForNetId(seat.Player) is not { } soul
            || !GodotObject.IsInstanceValid(soul.Node)) return;
        // Reset the previous interpolator on every visit. A late packet may refer to
        // an earlier visit to this same room.
        if (seat.Visit != before.Visit || seat.Room != before.Room)
        {
            var enabled = soul.IsNetworkDisplayEnabled;
            soul.SetNetworkDisplayEnabled(false);
            soul.SetMovementCenter(seat.Center * _scale);
            soul.SetNetworkDisplayEnabled(enabled);
        }
        soul.SetNetworkTargetPosition(seat.Center * _scale - soul.GetStandingMovementBoundsInNode().GetCenter());
    }

    private void DrainReports()
    {
        while (_mail.Updates.TryDequeue(out var update))
        {
            var seat = update.Seat;
            if (!_seats.TryGetValue(seat.Player, out var before) || _finished.Contains(seat.Player)
                || !_combat.Players.Any(p => p.NetId == seat.Player && p.Creature.IsAlive)) continue;
            if (before.Accepts(seat, update.Kind != HunterUpdate.Motion))
                UpdateSeat(seat);
            else if (seat.Visit != before.Visit || seat.Room != before.Room || update.Kind == HunterUpdate.Motion)
                continue;
            // A newer motion packet may have passed a reliable contact on another channel.
            switch (update.Kind)
            {
                case HunterUpdate.Ready: _ready.Add(seat.Player); break;
                case HunterUpdate.Finish: _finished.Add(seat.Player); break;
                case HunterUpdate.Bridge:
                    if (_map.Bridge.Grow(3f).Intersects(seat.Body)) _bridgeTouched = true;
                    break;
                case HunterUpdate.Stomp:
                    var then = _history[update.Tick % _history.Length];
                    if (then.Tick == update.Tick && then.Room == seat.Room && Frame.Tick - then.Tick is >= 0 and <= 22
                        && then.Stage != HunterStage.Stunned && then.Position.DistanceSquaredTo(seat.Center) < 25f * 25f)
                        _stomp = true;
                    break;
            }
        }
    }

    private void Report(HunterUpdate kind)
    {
        if (_arena.LocalSoul is not { ParticipatesInDanmaku: true } soul || !GodotObject.IsInstanceValid(soul.Node)) return;
        var center = soul.GetTrailSampleCenter() / _scale;
        if (!center.IsFinite() || !HunterKillerMaze.Bounds.HasPoint(center)) return;
        var next = _local.At(center);
        var entered = _local.Room != next.Room;
        _local = _seats[_me] = next;
        if (entered)
        {
            _warnedWave = -1;
            _lastBody = default;
            if (_guest) HunterKillerSync.Send(new HunterSoulMessage(_phase, _local, Frame.Tick, HunterUpdate.Enter));
        }
        if (_guest)
        {
            if (kind != HunterUpdate.Motion || !entered)
                HunterKillerSync.Send(new HunterSoulMessage(_phase, _local, Frame.Tick, kind));
            return;
        }
        if (kind == HunterUpdate.Ready) _ready.Add(_me);
        if (kind == HunterUpdate.Finish) _finished.Add(_me);
        if (kind == HunterUpdate.Bridge) _bridgeTouched = true;
        if (kind == HunterUpdate.Stomp) _stomp = true;
    }

    private void ReadLocal(float dt)
    {
        if (_arena.LocalSoul is not { ParticipatesInDanmaku: true } soul || !GodotObject.IsInstanceValid(soul.Node))
            return;
        _motionDue -= dt;
        if (_motionDue <= 0f || _local.Room != CameraRoom)
        {
            Report(HunterUpdate.Motion);
            _motionDue = _guest ? 0.05f : 0f;
        }
        var body = Logical(soul.GetMovementWorldRect());
        var onBridge = _bridgeSolid && Frame.BridgeAge < 0 && body.End.X > _map.Bridge.Position.X
            && body.Position.X < _map.Bridge.End.X && Math.Abs(body.End.Y - _map.Bridge.Position.Y) < 1f;
        if (onBridge && !_standingOnBridge) Report(HunterUpdate.Bridge);
        _standingOnBridge = onBridge;
        if (_lastBody.Size.Y > 0f && Frame.Tick >= _stompUntil
            && HunterKillerChase.CanStomp(Frame, CameraRoom, _lastBody, body))
        {
            _stompUntil = Frame.Tick + 15;
            Report(HunterUpdate.Stomp);
            DanmakuBlueSoulGameplay.SeekerBounce();
            DanmakuBlueSoulSounds.PlayBoop();
        }
        _lastBody = body;

        if (Frame.Warning && Frame.Room == CameraRoom && DanmakuArenaHost.IsVisible)
        {
            if (_warnedWave != Frame.Wave || _warnedRoom != Frame.Room)
            {
                _warnedWave = Frame.Wave;
                _warnedRoom = Frame.Room;
                _warning = 0f;
            }
            _warning += dt;
        }
        if (_warnedRoom != CameraRoom || !DanmakuArenaHost.IsVisible) _warnedWave = -1;
    }

    private void CheckAttack(MonsterModel enemy, int damage)
    {
        if (_warnedWave != Frame.Wave || _warning < 0.25f || Frame.Tick < _stompUntil
            || _arena.LocalSoul is not { ParticipatesInDanmaku: true } soul || !GodotObject.IsInstanceValid(soul.Node)
            || LocalContext.GetMe(_combat)?.Creature is not { IsAlive: true } player) return;
        var slot = _move == HunterKillerChase.Goop ? 0 : Frame.Wave;
        if ((_resolved & (1 << slot)) != 0 || DanmakuInvulnerability.IsInvulnerable(player)
            || !HunterKillerChase.Hit(Frame, _move, CameraRoom, Logical(soul.GetHurtboxWorldRect()))) return;
        _resolved |= 1 << slot;
        Achievements.StrAchievementTracker.NotifyBulletCollision(_me);
        _hits.Add(_move == HunterKillerChase.Goop
            ? DanmakuBulletResolveAction.ResolveTenderAsync(player, enemy)
            : DanmakuBulletResolveAction.ResolveContactAsync(player, enemy, damage,
                _move == HunterKillerChase.Bite ? "hunter.bite" : "hunter.puncture", (uint)slot));
    }

    private Rect2 Logical(Rect2 world) => new(world.Position / _scale, world.Size / _scale);

    private void ApplyBridge()
    {
        if (_bridgeSolid == Frame.HasBridge) return;
        if (Frame.HasBridge)
        {
            // A remote body's last report can trail the local position near the restoring lip.
            if (Frame.Tick > 0 && _arena.LocalSoul is { } soul && GodotObject.IsInstanceValid(soul.Node)
                && Logical(soul.GetMovementWorldRect()).Intersects(_map.Bridge)) return;
            DanmakuParkourSolids.SetDynamic(_map.BridgeId, new Rect2(_map.Bridge.Position * _scale, _map.Bridge.Size * _scale));
        }
        else DanmakuParkourSolids.RemoveDynamic(_map.BridgeId);
        _bridgeSolid = Frame.HasBridge;
    }

    internal void CollectDebugHitboxes(Action<Rect2, CanvasItem, Color> rect, Action<Vector2, float, CanvasItem, Color> circle)
    {
        if (Frame.Room != CameraRoom) return;
        rect(new Rect2((Frame.Position - new Vector2(10, 7)) * _scale, new Vector2(20, 3) * _scale), _root, Colors.Lime);
        if (Frame.Stage == HunterStage.Strike)
            circle(HunterKillerChase.Tip(Frame, _move) * _scale, _scale * (_move switch
                { HunterKillerChase.Bite => 10, HunterKillerChase.Goop => 6, _ => 4 }), _root, Colors.OrangeRed);
    }

    internal void Dispose()
    {
        _disposed = true;
        HunterKillerSync.End(_phase);
        _view.Dispose();
    }
}
