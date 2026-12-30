using BBT_STR.Combat.Patterns;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

// Only input travels over the wire. The sender never chooses a damage value,
// victim, hit result or power. One numbered edge/hold sample per tick.
internal record struct BoxingInputMessage(DanmakuNetworkPhaseId Phase, ushort Tick, BoxingKey Key, bool Substituted)
    : INetMessage, IPacketSerializable
{
    private const int KeyBits = 8;
    private const int TickBits = 9;
    public readonly bool ShouldBroadcast => false;
    public readonly bool ShouldBuffer => false;
    public readonly NetTransferMode Mode => NetTransferMode.Reliable;
    public readonly LogLevel LogLevel => LogLevel.Debug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Phase);
        // Five independent presses plus three directional holds. A release
        // changes dodge travel, so spectators also need the held directions.
        writer.WriteUInt(Tick, TickBits);
        writer.WriteUInt((byte)Key, KeyBits);
        writer.WriteBool(Substituted);
    }

    public void Deserialize(PacketReader reader) =>
        this = new(reader.Read<DanmakuNetworkPhaseId>(), (ushort)reader.ReadUInt(TickBits),
            (BoxingKey)reader.ReadUInt(KeyBits), reader.ReadBool());
}

internal sealed class BoxingSync
{
    private static INetGameService? _service;
    private static readonly Dictionary<DanmakuNetworkPhaseId, BoxingSync> Pending = [];
    private readonly Dictionary<ulong, (BoxingKey Key, bool Substituted)?[]> _received = [];
    private int _next;
    internal bool Substituted { get; private set; }

    internal static void Bind()
    {
        var service = RunManager.Instance?.NetService;
        if (ReferenceEquals(_service, service)) return;
        Clear();
        if (service?.Type.IsMultiplayer() != true) return;
        _service = service;
        service.RegisterMessageHandler<BoxingInputMessage>(Receive);
    }

    internal static void Clear()
    {
        _service?.UnregisterMessageHandler<BoxingInputMessage>(Receive);
        _service = null;
        Pending.Clear();
    }

    private static BoxingSync For(DanmakuNetworkPhaseId phase)
    {
        if (!Pending.TryGetValue(phase, out var sync))
            Pending[phase] = sync = new BoxingSync();
        return sync;
    }

    internal static BoxingSync Begin()
    {
        Bind();
        if (_service == null || DanmakuNetworkPhase.Current is not { } phase) return new();
        foreach (var key in Pending.Keys.Where(k => k != phase.Id &&
            !DanmakuNetworkPhase.CanReceiveNext(phase.Combat, k)).ToArray())
            Pending.Remove(key);
        return For(phase.Id);
    }

    private static void Receive(BoxingInputMessage data, ulong sender)
    {
        if (data.Tick >= BoxingRound.MaxFrames ||
            sender == LocalContext.NetId || _service is not { IsConnected: true } service ||
            CombatManager.Instance?.DebugOnlyGetState() is not { } combat ||
            combat.Encounter is not (PunchConstructNormal or PunchOffEventEncounter) ||
            !combat.Players.Any(p => p.NetId == sender) ||
            (DanmakuNetworkPhase.Current?.Id != data.Phase && !DanmakuNetworkPhase.CanReceiveNext(combat, data.Phase)))
            return;
        if (service.Type != NetGameType.Host &&
            (service is not INetClientGameService { NetClient: { } client } || client.HostNetId != sender)) return;
        var sync = For(data.Phase);
        if (data.Tick < sync._next) return;
        if (!sync._received.TryGetValue(sender, out var tape))
            sync._received[sender] = tape = new (BoxingKey, bool)?[BoxingRound.MaxFrames];
        // The pilot cannot mark their own punches as substituted.
        tape[data.Tick] ??= (data.Key, service.Type != NetGameType.Host && data.Substituted);
    }

    internal static bool Connected(ulong id) =>
        RunManager.Instance?.RunLobby is not { } lobby || lobby.PlayerIds.Contains(id);

    internal bool Take(ulong pilot, int tick, BoxingKey local, out BoxingKey key)
    {
        key = BoxingKey.None;
        if (tick != _next || tick >= BoxingRound.MaxFrames) return false;
        if (_service is not { IsConnected: true } service || DanmakuNetworkPhase.Current is not { } phase)
        {
            Substituted |= _service != null;
            key = local;
            _next++;
            return true;
        }
        bool host = service.Type == NetGameType.Host;
        if (pilot == service.NetId) key = local;
        else
        {
            // A spectator follows the host; the host accepts only the selected seat.
            ulong source = pilot;
            if (!host)
            {
                if (service is not INetClientGameService { NetClient: { } client }) return false;
                source = client.HostNetId;
            }
            if (_received.TryGetValue(source, out var tape) && tape[tick] is { } input)
            {
                key = input.Key;
                Substituted |= input.Substituted;
            }
            else if (!host || Connected(pilot)) return false;
            else Substituted = true; // don't learn from idle ticks filled by the host
        }
        if (host || pilot == service.NetId)
            service.SendMessage(new BoxingInputMessage(phase.Id, (ushort)tick, key, host && Substituted));
        _next++;
        return true;
    }
}
