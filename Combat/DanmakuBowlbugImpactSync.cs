using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

internal enum BowlbugContact { Miss, Card, Soul }

// There is a single physical attacker. Resolve the first interception once for the whole
// party, including a remote soul crossing the flight path ahead of the intended target.
internal record struct DanmakuBowlbugImpact(DanmakuNetworkPhaseId Phase, uint Actor, int Dash,
    float Progress, BowlbugContact Kind, ulong PlayerId) : INetMessage, IPacketSerializable
{
    public readonly bool ShouldBroadcast => false;
    public readonly bool ShouldBuffer => false;
    public readonly NetTransferMode Mode => NetTransferMode.Reliable;
    public readonly LogLevel LogLevel => LogLevel.Debug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Phase);
        writer.WriteUInt(Actor, 32);
        writer.WriteUInt((uint)Dash, 2);
        writer.WriteFloat(Progress);
        writer.WriteUInt((uint)Kind, 2);
        writer.WriteULong(PlayerId, 64);
    }

    public void Deserialize(PacketReader reader) =>
        this = new(reader.Read<DanmakuNetworkPhaseId>(), reader.ReadUInt(32), (int)reader.ReadUInt(2),
            reader.ReadFloat(), (BowlbugContact)reader.ReadUInt(2), reader.ReadULong(64));
}

internal static class DanmakuBowlbugImpactSync
{
    private static INetGameService? _service;
    private static readonly Dictionary<(DanmakuNetworkPhaseId, uint, int), DanmakuBowlbugImpact> Pending = [];

    internal static void EnsureNetHandlerRegistered()
    {
        var service = RunManager.Instance?.NetService;
        if (ReferenceEquals(service, _service))
            return;
        ClearNetHandlerBinding();
        if (service?.Type.IsMultiplayer() != true)
            return;
        _service = service;
        service.RegisterMessageHandler<DanmakuBowlbugImpact>(Receive);
    }

    internal static void ClearNetHandlerBinding()
    {
        _service?.UnregisterMessageHandler<DanmakuBowlbugImpact>(Receive);
        _service = null;
        Pending.Clear();
    }

    internal static bool IsGuest => _service is INetClientGameService && DanmakuNetworkPhase.Current != null;

    internal static void Publish(DanmakuBowlbugImpact hit)
    {
        if (_service is { Type: NetGameType.Host, IsConnected: true })
            _service.SendMessage(hit);
    }

    internal static bool TryRead(uint actor, int dash, out DanmakuBowlbugImpact result)
    {
        result = default;
        return DanmakuNetworkPhase.Current is { } phase && Pending.Remove((phase.Id, actor, dash), out result);
    }

    private static void Receive(DanmakuBowlbugImpact message, ulong sender)
    {
        if (_service is not INetClientGameService { NetClient: { } client } || sender != client.HostNetId
            || CombatManager.Instance?.DebugOnlyGetState() is not { } combat
            || message.Dash is < 0 or >= Patterns.DanmakuBowlbugCharge.Dashes
            || !float.IsFinite(message.Progress) || message.Progress is < 0 or > 1 || !Enum.IsDefined(message.Kind)
            || (DanmakuNetworkPhase.Current?.Id != message.Phase && !DanmakuNetworkPhase.CanReceiveNext(combat, message.Phase)))
            return;

        foreach (var key in Pending.Keys.Where(k => k.Item1 != message.Phase && k.Item1 != DanmakuNetworkPhase.Current?.Id).ToArray())
            Pending.Remove(key);
        Pending.TryAdd((message.Phase, message.Actor, message.Dash), message);
    }
}
