using Godot;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

internal enum CyanDecision : byte { Request, Accept, Refuse, Finished }

/// <summary>The host recomputes every edge and supplies its own hit positions.
/// Proposals are never rebroadcast to the other players.</summary>
internal record struct CyanCutMessage(DanmakuNetworkPhaseId Phase, ulong Player, uint Sequence,
    CyanDecision Decision, Vector2 Origin, Vector2 Direction, CyanLink[] Path) : INetMessage, IPacketSerializable
{
    private const int IndexBits = 5; // 20 targets, with parent indices up to 18.
    public readonly bool ShouldBroadcast => false;
    public readonly bool ShouldBuffer => false;
    public readonly NetTransferMode Mode => NetTransferMode.Reliable;
    public readonly LogLevel LogLevel => LogLevel.Debug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Phase);
        writer.WriteULong(Player, 64);
        writer.WriteUInt(Sequence, 32);
        writer.WriteByte((byte)Decision);
        writer.WriteFloat(Origin.X);
        writer.WriteFloat(Origin.Y);
        writer.WriteFloat(Direction.X);
        writer.WriteFloat(Direction.Y);
        if (Path.Length > CyanChain.Limit) throw new ArgumentOutOfRangeException(nameof(Path));
        writer.WriteUInt((uint)Path.Length, IndexBits);
        foreach (var hit in Path)
        {
            writer.Write(hit.Target.Key);
            writer.WriteUInt((uint)hit.Parent, IndexBits);
            writer.WriteFloat(hit.Target.Center.X);
            writer.WriteFloat(hit.Target.Center.Y);
        }
    }

    public void Deserialize(PacketReader reader)
    {
        Phase = reader.Read<DanmakuNetworkPhaseId>();
        Player = reader.ReadULong(64);
        Sequence = reader.ReadUInt(32);
        Decision = (CyanDecision)reader.ReadByte();
        Origin = new(reader.ReadFloat(), reader.ReadFloat());
        Direction = new(reader.ReadFloat(), reader.ReadFloat());
        var count = reader.ReadUInt(IndexBits);
        if (count > CyanChain.Limit) throw new System.IO.InvalidDataException("Invalid cyan chain length.");
        Path = new CyanLink[count];
        for (var i = 0; i < count; i++)
        {
            var key = reader.Read<DanmakuBulletKey>();
            var parent = (int)reader.ReadUInt(IndexBits);
            if (parent >= Math.Max(1, i)) throw new System.IO.InvalidDataException("Invalid cyan link.");
            var center = new Vector2(reader.ReadFloat(), reader.ReadFloat());
            Path[i] = new(new(key, center), parent, i == 0 ? 0 : Path[parent].Level + 1);
        }
    }
}

/// <summary>One frozen field. Reservations are immediate, removal is driven by
/// the same post-thaw flight clock that draws the impacts.</summary>
internal sealed class CyanCuts
{
    private readonly DanmakuArena _arena;
    private readonly DanmakuNetworkPhase? _phase;
    private readonly DanmakuBulletNetworkState? _network;
    private readonly INetGameService? _service;
    private readonly ulong _local;
    private readonly CyanLedger _ledger;
    private readonly HashSet<ulong> _finished = [];
    private bool _confirmedEnd;
    internal int BladeCount { get; }
    internal int ChainLimit { get; }
    internal bool CutOrdinal(uint ordinal) =>
        _shots.Any(s => s.Flight.Path.Any(h => h.Target.Key.Ordinal == ordinal));
    internal bool FullChain => _shots.Any(s => s.Flight.Path.Length == ChainLimit);
    private readonly CyanHitstop _hitstop = new();
    private readonly List<StrAudio.Voice> _voices = [];
    internal CyanSoundCues Sounds { get; }
    private readonly Dictionary<uint, CyanLink[]> _pending = [];
    private readonly List<CyanTarget> _unreserved = [];
    private readonly List<CyanTarget> _live = [];
    private readonly List<(CyanRebound Flight, CyanProjectile?[] Targets)> _shots = [];
    private float _releaseFrame;
    private float _tail = -1;
    private float _finishAt = CyanTide.Duration;
    internal bool Finishing => _tail >= 0 && _tail < _finishAt;
    internal int Broken => _shots.Sum(s => s.Flight.Broken);
    internal int Reserved => _shots.Sum(s => s.Flight.Path.Length - s.Flight.Broken);
    private uint _next;
    internal CyanView View { get; }
    internal List<CyanTarget> Choices => _pending.Count == 0 ? _live : _unreserved;
    internal int Knives => _ledger.Remaining(_local);
    internal bool CanAim => Knives > _pending.Count;
    internal int Pending => _pending.Count;
    internal int Remaining(ulong id) => _ledger.Remaining(id);

    internal float ImpactScale(bool forSoul)
    {
        if (!_hitstop.NeedsSample) return 1;
        var dt = DanmakuTimingLock.ToUnscaledDelta((float)_arena.Node.GetProcessDeltaTime());
        var scale = _hitstop.Sample(Engine.GetProcessFrames(), dt, out var held);
        if (held > 0 && !SoulSimulation.IsPractice) DanmakuTimeStopController.HoldWorldTime(held);
        return forSoul ? _hitstop.InputScale : scale;
    }

    internal CyanCuts(DanmakuArena arena)
    {
        _arena = arena;
        BladeCount = arena.BulletField.Reading ? 1 : CyanChain.Blades;
        ChainLimit = arena.BulletField.Reading ? 5 : CyanChain.Limit;
        _ledger = new CyanLedger(BladeCount);
        Sounds = new CyanSoundCues(PlayCue);
        if (!SoulSimulation.IsPractice)
        {
            _phase = DanmakuNetworkPhase.Current;
            _local = arena.LocalSoul?.BoundPlayerNetId ?? 0;
            if (DanmakuBulletResolveAction.UsesActionQueue && _phase != null)
            {
                _network = DanmakuBulletNetworkState.For(_phase.Combat);
                _service = RunManager.Instance.NetService;
            }
        }
        View = new CyanView(arena);
        ReadField();
    }

    private void PlayCue(string file, float gain)
    {
        if (DanmakuTimeStopSounds.Play(file, gain) is { } voice) _voices.Add(voice);
    }

    internal void ReadField()
    {
        _arena.BulletField.ReadCutTargets(_live, _network);
        if (_pending.Count == 0) return;
        _unreserved.Clear();
        foreach (var target in _live)
        {
            var reserved = false;
            foreach (var path in _pending.Values)
                if (CyanChain.Contains(path, target.Key)) { reserved = true; break; }
            if (!reserved) _unreserved.Add(target);
        }
    }

    internal void Submit(Vector2 origin, Vector2 direction, CyanLink[] path)
    {
        if (!CanAim || !DanmakuTimeStopController.AllowsSoulMovement) return;
        var request = new CyanCutMessage(_phase?.Id ?? default, _local, ++_next,
            CyanDecision.Request, origin, direction, path);
        if (_service == null || _service.Type == NetGameType.Host)
            Decide(request);
        else if (_service.IsConnected)
        {
            _pending[request.Sequence] = path;
            _service.SendMessage(request);
        }
        ReadField();
    }

    internal void Receive(INetGameService service, CyanCutMessage message, ulong sender)
    {
        if (!ReferenceEquals(service, _service) || !service.IsConnected || _phase == null ||
            !ReferenceEquals(_phase, DanmakuNetworkPhase.Current) || _phase.Id != message.Phase ||
            !ReferenceEquals(_phase.Arena, _arena) || !_phase.TimeStopAccepted) return;

        if (service.Type == NetGameType.Host)
        {
            if (message.Player != sender || sender == service.NetId
                || RunManager.Instance.RunLobby is { } lobby && !lobby.PlayerIds.Contains(sender)) return;
            if (message.Decision == CyanDecision.Finished && message.Path.Length == 0 && _arena.BulletField.Reading)
            {
                _finished.Add(sender);
                return;
            }
            if (message.Decision == CyanDecision.Request && !_finished.Contains(sender)) Decide(message);
            return;
        }
        if (service is not INetClientGameService { NetClient: { } client } || sender != client.HostNetId) return;
        if (message.Decision == CyanDecision.Finished && message.Player == sender &&
            message.Path.Length == 0 && _arena.BulletField.Reading)
        {
            _confirmedEnd = true;
            return;
        }
        if (message.Decision is not (CyanDecision.Accept or CyanDecision.Refuse)
            || !_ledger.Begin(message.Player, message.Sequence)) return;

        if (message.Player == _local) _pending.Remove(message.Sequence);
        if (message.Decision == CyanDecision.Accept && message.Path.Length > 0) Apply(message);
        else if (message.Player == _local) View.Refused();
    }

    private void Decide(CyanCutMessage request)
    {
        if (!_ledger.Begin(request.Player, request.Sequence)) return;
        ReadField();
        // A late request precedes that peer's Finished on this reliable stream.
        // No extension to local controls, no grace period for moving hazards.
        var inTransit = _arena.BulletField.Reading && request.Player != _local &&
            _tail >= 0 && !_confirmedEnd && !DanmakuTimeStopController.IsActive;
        var eligible = Eligible(request);
        var result = (DanmakuTimeStopController.AllowsSoulMovement || inTransit) && _ledger.Remaining(request.Player) > 0
            && eligible
            ? CyanLedger.Verify(_live, request.Origin, request.Direction, request.Path, ChainLimit)
            : null;
        if (result == null)
        {
            if (request.Player == _local) View.Refused();
            else if (_service?.IsConnected == true)
                _service.SendMessage(request with { Decision = CyanDecision.Refuse, Path = [] }, request.Player);
            return;
        }
        var accepted = request with { Decision = CyanDecision.Accept, Path = result };
        Apply(accepted);
        if (_service?.IsConnected == true) _service.SendMessage(accepted);
    }

    private bool Eligible(CyanCutMessage request)
    {
        if (_service == null) return true;
        if (!_service.IsConnected || !ReferenceEquals(_phase, DanmakuNetworkPhase.Current)
            || _phase?.Combat.Players.FirstOrDefault(p => p.NetId == request.Player) is not { Creature.IsDead: false }
            || _arena.TryGetSoulForNetId(request.Player) is not { ParticipatesInDanmaku: true } soul
            || !GodotObject.IsInstanceValid(soul.Node)) return false;
        // Remote display positions interpolate 50 ms samples. Check plausibility against
        // that display, then apply the exact 60 px reach to the submitted lock position.
        return _arena.BulletCoordinateBounds.Grow(1).HasPoint(request.Origin)
            && _arena.BulletField.SoulRectInField(soul).GetCenter().DistanceTo(request.Origin)
                <= DanmakuSoul.MoveSpeedPxPerSec * 0.35f;
    }

    private void Apply(CyanCutMessage cut)
    {
        if (!_ledger.Spend(cut.Player)) return;
        // The network tombstone also protects late replicas and queued hits.
        foreach (var hit in cut.Path) _network?.Cut(hit.Target.Key);
        var field = _arena.BulletField;
        var flight = new CyanRebound(cut.Path,cut.Origin,cut.Direction,field.PlayableBounds);
        var targets = field.ReserveCyanRoute(cut.Path);
        _shots.Add((flight,targets));
        View.Strike(flight,cut.Player == _local);
        Sounds.Accept(cut.Player == _local, DanmakuTimeStopController.SecondsLeft);
        _finishAt = Mathf.Max(_finishAt,flight.Life);
        if (_tail >= 0)
        {
            // A reliable confirmation may arrive after the local clock ran out.
            flight.Release();
            AdvanceFlight(flight,targets,_tail);
        }
    }

    internal void WindUp(float dt)
    {
        foreach (var (flight,targets) in _shots)
        {
            flight.WindUp(dt);
            targets[0]?.Launch(flight.Position);
        }
    }

    public void Dispose()
    {
        foreach (var voice in _voices) voice.Stop();
        _voices.Clear();
        if (Reserved > 0)
            _arena.BulletField.RemoveBulletsWhere(b => b.CyanReserved);
        _shots.Clear();
        _pending.Clear();
        View.Dispose();
    }

    internal void Thaw()
    {
        _hitstop.Thaw(Engine.GetProcessFrames());
        _releaseFrame = _arena.BulletField.PracticeTargets?.Frame ?? 0;
        _tail = 0;
        foreach (var shot in _shots) shot.Flight.Release();
        _pending.Clear();
        _live.Clear();
        _unreserved.Clear();
        View.Thaw();
        Sounds.Thaw();
        if (_arena.BulletField.Reading && _service is { IsConnected: true, Type: not NetGameType.Host })
            SendFinished(_service);
    }

    private void SendFinished(INetGameService service)
    {
        if (_phase == null || !ReferenceEquals(_phase, DanmakuNetworkPhase.Current)) return;
        service.SendMessage(new CyanCutMessage(_phase.Id, service.NetId, 0,
            CyanDecision.Finished, Vector2.Zero, Vector2.Zero, []));
    }

    // Confirmation follows all host decisions. A disconnected reader need not
    // close its book. The single-player and practice paths never send packets.
    internal bool FinishReading()
    {
        if (_confirmedEnd || _service is not { IsConnected: true } service || _phase == null) return true;
        if (service.Type != NetGameType.Host) return false;
        if (_phase.Combat.Players.Any(p => p.NetId != service.NetId && p.Creature.IsAlive &&
            !_finished.Contains(p.NetId) && Patterns.KnowledgeExchange.Connected(p))) return false;
        _confirmedEnd = true;
        SendFinished(service);
        return true;
    }

    internal void TickTail(float dt)
    {
        if (!Finishing) return;
        _tail += dt;
        var impact = false;
        foreach (var (flight,targets) in _shots)
            impact |= AdvanceFlight(flight,targets,dt);
        View.TickTail(dt);
        Sounds.Tick(impact, impact && Reserved == 0, View.ConfirmedCount);
        if (impact) _hitstop.Strike(Engine.GetProcessFrames());
        if (!Finishing) View.Dispose();
    }

    private bool AdvanceFlight(CyanRebound flight, CyanProjectile?[] targets, float dt)
    {
        var first = flight.Broken;
        var stage = _arena.BulletField.PracticeTargets;
        for (var i = Math.Max(1, first); i < targets.Length; i++)
        {
            if (targets[i] is not { } target) continue;
            // Evaluate contact at its actual beat even on a long frame. Past
            // impacts keep their positions, while the next links continue to move.
            var age = Mathf.Min(flight.FlightAge + dt, flight.ImpactAt(i));
            flight.Track(i, target.Follow(stage, _releaseFrame + age * 30, age, age - flight.FlightAge));
        }
        flight.Advance(dt);
        if (first == 0) targets[0]?.Launch(flight.Position);
        if (first == flight.Broken) return false;
        _arena.BulletField.RemoveBulletsWhere(b => b.CyanReserved && b.NetworkKey is { } key &&
            CyanChain.Contains(flight.Path.AsSpan(first,flight.Broken-first),key));
        for (var i=first;i<flight.Broken;i++) View.Impact(flight,i);
        return true;
    }
}
