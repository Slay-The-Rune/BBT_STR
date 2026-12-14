using BBT_STR.Combat.Patterns;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

// Lock and contact results come from the seated player. Shield angle replication is
// intentionally visual only. Never infer a miss from a remote, interpolated angle.
internal record struct DanmakuKinCue(DanmakuNetworkPhaseId Phase, byte Index, byte Result)
    : INetMessage, IPacketSerializable
{
    public readonly bool ShouldBroadcast => true;
    public readonly bool ShouldBuffer => false;
    public readonly NetTransferMode Mode => NetTransferMode.Reliable;
    public readonly LogLevel LogLevel => LogLevel.Debug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Phase);
        writer.WriteByte(Index);
        writer.WriteByte(Result);
    }

    public void Deserialize(PacketReader reader) =>
        this = new(reader.Read<DanmakuNetworkPhaseId>(), reader.ReadByte(), reader.ReadByte());
}

internal static class DanmakuKinSync
{
    private static readonly Dictionary<(DanmakuNetworkPhaseId, ulong, byte), byte> Pending = [];
    private static INetGameService? _service;

    internal static void EnsureNetHandlerRegistered()
    {
        var service = RunManager.Instance?.NetService;
        if (ReferenceEquals(service, _service)) return;
        ClearNetHandlerBinding();
        if (service?.Type.IsMultiplayer() != true) return;
        _service = service;
        service.RegisterMessageHandler<DanmakuKinCue>(Receive);
    }

    internal static void ClearNetHandlerBinding()
    {
        _service?.UnregisterMessageHandler<DanmakuKinCue>(Receive);
        _service = null;
        Pending.Clear();
    }

    internal static async ValueTask<byte> ReadAsync(byte index, byte local, byte cancelled = 0,
        byte maximum = (byte)KinSide.Up)
    {
        if (_service == null || DanmakuNetworkPhase.Current is not { } phase) return local;
        if (DanmakuGreenSoulTurn.SoloNetId is not { } owner) return cancelled;
        if (LocalContext.NetId == owner)
        {
            if (_service.IsConnected) _service.SendMessage(new DanmakuKinCue(phase.Id, index, local));
            return local;
        }

        var player = phase.Combat.Players.FirstOrDefault(p => p.NetId == owner);
        var waited = 0f;
        while (_service is { IsConnected: true } && DanmakuNetworkPhase.Current == phase)
        {
            if (Pending.Remove((phase.Id, owner, index), out var value)) return value <= maximum ? value : cancelled;
            if (player?.Creature.IsAlive != true) return cancelled;
            waited += await DanmakuFrameWait.NextClampedDeltaAsync();
            if (waited > 8f) throw new TimeoutException($"Missing Kin cue {index} on round {phase.Id.Round}.");
        }
        return cancelled;
    }

    private static void Receive(DanmakuKinCue cue, ulong sender)
    {
        if (sender == LocalContext.NetId || cue.Result > (byte)KinDefense.Withdrawn || cue.Index >= 64
            || CombatManager.Instance?.DebugOnlyGetState() is not { } combat
            || (DanmakuNetworkPhase.Current?.Id != cue.Phase && !DanmakuNetworkPhase.CanReceiveNext(combat, cue.Phase)))
            return;

        foreach (var key in Pending.Keys.Where(k => k.Item1 != cue.Phase
            && k.Item1 != DanmakuNetworkPhase.Current?.Id).ToArray()) Pending.Remove(key);
        Pending.TryAdd((cue.Phase, sender, cue.Index), cue.Result);
    }
}
