using BBT_STR.Combat.Patterns;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

internal enum StoneUpdate : byte { Cut, Finished, Verdict }

internal record struct StoneMessage(DanmakuNetworkPhaseId Phase, StoneCuts Cuts, StoneUpdate Kind)
    : INetMessage, IPacketSerializable
{
    public readonly bool ShouldBroadcast => true;
    public readonly bool ShouldBuffer => false;
    public readonly NetTransferMode Mode => NetTransferMode.Reliable;
    public readonly LogLevel LogLevel => LogLevel.Debug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Phase);
        writer.WriteULong(Cuts.A, 64);
        writer.WriteULong(Cuts.B, 64);
        writer.WriteULong(Cuts.C, 64);
        writer.WriteULong(Cuts.D, 64);
        writer.WriteULong(Cuts.E, 33);
        writer.WriteUInt((uint)Kind, 2);
    }

    public void Deserialize(PacketReader reader) =>
        this = new(reader.Read<DanmakuNetworkPhaseId>(),
            new StoneCuts(reader.ReadULong(64), reader.ReadULong(64), reader.ReadULong(64),
                reader.ReadULong(64), reader.ReadULong(33)),
            (StoneUpdate)reader.ReadUInt(2));
}

// Full snapshots make a repeated cut or a late visual update harmless. Only
// the host seals the block. Disconnected artists leave their last cuts behind.
internal sealed class DanmakuSculptureSync
{
    private static INetGameService? _service;
    private static readonly Dictionary<DanmakuNetworkPhaseId, DanmakuSculptureSync> Pending = [];
    private readonly HashSet<ulong> _finished = [];
    private StoneCuts _mine;
    private StoneCuts _shared;
    private StoneCuts? _final;
    internal StoneCuts Shared => _final ?? _shared;

    internal static void EnsureNetHandlerRegistered()
    {
        var service = RunManager.Instance?.NetService;
        if (ReferenceEquals(service, _service)) return;
        ClearNetHandlerBinding();
        if (service?.Type.IsMultiplayer() != true) return;
        _service = service;
        service.RegisterMessageHandler<StoneMessage>(Receive);
    }

    internal static void ClearNetHandlerBinding()
    {
        _service?.UnregisterMessageHandler<StoneMessage>(Receive);
        _service = null;
        Pending.Clear();
    }

    private static DanmakuSculptureSync For(DanmakuNetworkPhaseId id)
    {
        if (Pending.TryGetValue(id, out var work)) return work;
        foreach (var old in Pending.Keys.Where(k => k != DanmakuNetworkPhase.Current?.Id).ToArray())
            Pending.Remove(old);
        return Pending[id] = new();
    }

    internal static DanmakuSculptureSync Begin()
    {
        EnsureNetHandlerRegistered();
        return _service != null && DanmakuNetworkPhase.Current is { } phase ? For(phase.Id) : new();
    }

    private static void Receive(StoneMessage msg, ulong sender)
    {
        if (sender == LocalContext.NetId || CombatManager.Instance?.DebugOnlyGetState() is not { } combat ||
            (DanmakuNetworkPhase.Current?.Id != msg.Phase && !DanmakuNetworkPhase.CanReceiveNext(combat, msg.Phase)) ||
            !combat.Players.Any(p => p.NetId == sender)) return;
        var work = For(msg.Phase);
        if (work._final.HasValue) return;
        if (msg.Kind == StoneUpdate.Verdict)
        {
            if (_service is INetClientGameService { NetClient: { } client } && sender == client.HostNetId)
                work._final = msg.Cuts;
            return;
        }
        if (msg.Kind > StoneUpdate.Finished || work._finished.Contains(sender)) return;
        work._shared |= msg.Cuts;
        if (msg.Kind == StoneUpdate.Finished) work._finished.Add(sender);
    }

    private static void Send(StoneCuts cuts, StoneUpdate kind)
    {
        if (_service is { IsConnected: true } service && DanmakuNetworkPhase.Current is { } phase)
            service.SendMessage(new StoneMessage(phase.Id, cuts, kind));
    }

    internal void Carve(int cell)
    {
        if (_final.HasValue || _shared.Has(cell)) return;
        _mine |= StoneCuts.Cell(cell);
        _shared |= _mine;
        Send(_mine, StoneUpdate.Cut);
    }

    internal void Finish() => Send(_mine, StoneUpdate.Finished);

    internal static bool Connected(ulong id) =>
        RunManager.Instance.RunLobby is not { } lobby || lobby.PlayerIds.Contains(id);

    internal bool Sealed()
    {
        if (_final.HasValue || _service is not { IsConnected: true } service ||
            DanmakuNetworkPhase.Current is not { } phase) return true;
        if (service.Type != NetGameType.Host) return false;
        foreach (var p in phase.Combat.Players)
            if (p.Creature.IsAlive && !LocalContext.IsMe(p) && Connected(p.NetId) && !_finished.Contains(p.NetId))
                return false;
        _final = _shared;
        Send(_shared, StoneUpdate.Verdict);
        return true;
    }
}
