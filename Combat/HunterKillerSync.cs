using BBT_STR.Combat.Patterns;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

internal enum HunterUpdate : byte { Motion, Ready, Enter, Bridge, Stomp, Finish }

/// <summary>Only the host consumes a player's inputs. A door is a reliable visit boundary.</summary>
internal record struct HunterSoulMessage(DanmakuNetworkPhaseId Phase, HunterSeat Seat, int Tick, HunterUpdate Kind)
    : INetMessage, IPacketSerializable
{
    public readonly bool ShouldBroadcast => false;
    public readonly bool ShouldBuffer => false;
    public readonly NetTransferMode Mode => Kind == HunterUpdate.Motion ? NetTransferMode.Unreliable : NetTransferMode.Reliable;
    public readonly LogLevel LogLevel => LogLevel.VeryDebug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Phase);
        WriteSeat(writer, Seat);
        writer.WriteInt(Tick);
        writer.WriteByte((byte)Kind);
    }

    public void Deserialize(PacketReader reader) =>
        this = new(reader.Read<DanmakuNetworkPhaseId>(), ReadSeat(reader), reader.ReadInt(), (HunterUpdate)reader.ReadByte());

    internal static void WriteSeat(PacketWriter writer, HunterSeat seat)
    {
        writer.WriteULong(seat.Player, 64);
        writer.WriteUInt(seat.Visit, 32);
        writer.WriteUInt(seat.Sequence, 32);
        writer.WriteByte(seat.Room);
        writer.WriteFloat(seat.Local.X);
        writer.WriteFloat(seat.Local.Y);
    }

    internal static HunterSeat ReadSeat(PacketReader reader) =>
        new(reader.ReadULong(64), reader.ReadUInt(32), reader.ReadUInt(32), reader.ReadByte(),
            new Vector2(reader.ReadFloat(), reader.ReadFloat()));
}

/// <summary>Small ordered 30 Hz state stream. Door, bridge, aim, and attack frames cannot overtake one another.</summary>
internal record struct HunterWorldMessage(DanmakuNetworkPhaseId Phase, int Move, HunterFrame Frame, HunterSeat[] Seats, bool Commit)
    : INetMessage, IPacketSerializable
{
    public readonly bool ShouldBroadcast => false;
    public readonly bool ShouldBuffer => false;
    public readonly NetTransferMode Mode => NetTransferMode.Reliable;
    public readonly LogLevel LogLevel => LogLevel.VeryDebug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Phase);
        writer.WriteInt(Move);
        var f = Frame;
        writer.WriteInt(f.Tick);
        writer.WriteByte((byte)f.Stage);
        writer.WriteInt(f.Age);
        writer.WriteByte((byte)f.Wave);
        writer.WriteULong(f.Target, 64);
        writer.WriteFloat(f.Position.X);
        writer.WriteFloat(f.Position.Y);
        writer.WriteFloat(f.From.X);
        writer.WriteFloat(f.From.Y);
        writer.WriteFloat(f.Aim.X);
        writer.WriteFloat(f.Aim.Y);
        writer.WriteInt(f.BridgeAge);
        writer.WriteInt(f.Entered);
        writer.WriteInt(f.PreviousRoom);
        writer.WriteByte(checked((byte)Seats.Length));
        foreach (var seat in Seats) HunterSoulMessage.WriteSeat(writer, seat);
        writer.WriteBool(Commit);
    }

    public void Deserialize(PacketReader reader)
    {
        Phase = reader.Read<DanmakuNetworkPhaseId>();
        Move = reader.ReadInt();
        Frame = new(reader.ReadInt(), (HunterStage)reader.ReadByte(), reader.ReadInt(), reader.ReadByte(),
            reader.ReadULong(64), new Vector2(reader.ReadFloat(), reader.ReadFloat()),
            new Vector2(reader.ReadFloat(), reader.ReadFloat()), new Vector2(reader.ReadFloat(), reader.ReadFloat()),
            reader.ReadInt(), reader.ReadInt(), reader.ReadInt());
        Seats = new HunterSeat[reader.ReadByte()];
        for (var i = 0; i < Seats.Length; i++) Seats[i] = HunterSoulMessage.ReadSeat(reader);
        Commit = reader.ReadBool();
    }
}

internal static class HunterKillerSync
{
    private static INetGameService? _service;
    private static readonly Dictionary<DanmakuNetworkPhaseId, Inbox> Mail = [];

    internal sealed class Inbox
    {
        internal readonly Queue<HunterSoulMessage> Updates = [];
        internal readonly Queue<HunterWorldMessage> Frames = [];
        internal int LastTick = -1;
        internal bool Committed;
    }

    internal static bool Guest => _service is INetClientGameService;
    internal static bool Online => _service is { IsConnected: true };

    internal static void EnsureNetHandlerRegistered()
    {
        var service = RunManager.Instance?.NetService;
        if (ReferenceEquals(service, _service)) return;
        ClearNetHandlerBinding();
        if (service?.Type.IsMultiplayer() != true) return;
        _service = service;
        service.RegisterMessageHandler<HunterSoulMessage>(ReceivePlayer);
        service.RegisterMessageHandler<HunterWorldMessage>(ReceiveWorld);
    }

    internal static void ClearNetHandlerBinding()
    {
        _service?.UnregisterMessageHandler<HunterSoulMessage>(ReceivePlayer);
        _service?.UnregisterMessageHandler<HunterWorldMessage>(ReceiveWorld);
        _service = null;
        Mail.Clear();
    }

    internal static Inbox For(DanmakuNetworkPhaseId phase)
    {
        if (!Mail.TryGetValue(phase, out var box))
        {
            foreach (var old in Mail.Keys.Where(k => k != DanmakuNetworkPhase.Current?.Id).ToArray())
                Mail.Remove(old);
            Mail[phase] = box = new();
        }
        return box;
    }

    internal static void End(DanmakuNetworkPhaseId phase) => Mail.Remove(phase);

    internal static void Send(HunterSoulMessage message)
    {
        if (Guest && Online) _service!.SendMessage(message);
    }

    internal static void Send(HunterWorldMessage message)
    {
        if (_service is { Type: NetGameType.Host, IsConnected: true }) _service.SendMessage(message);
    }

    private static bool Expected(ICombatState combat, DanmakuNetworkPhaseId phase) =>
        DanmakuNetworkPhase.Current?.Id == phase || DanmakuNetworkPhase.CanReceiveNext(combat, phase);

    private static void ReceivePlayer(HunterSoulMessage message, ulong sender)
    {
        if (_service?.Type != NetGameType.Host || message.Seat.Player != sender || !message.Seat.Valid
            || !Enum.IsDefined(message.Kind) || message.Tick is < 0 or > 270
            || CombatManager.Instance?.DebugOnlyGetState() is not { } combat || !Expected(combat, message.Phase)
            || !combat.Players.Any(p => p.NetId == sender && p.Creature.IsAlive)) return;
        var queue = For(message.Phase).Updates;
        if (queue.Count < 512) queue.Enqueue(message);
    }

    private static void ReceiveWorld(HunterWorldMessage message, ulong sender)
    {
        var f = message.Frame;
        var length = HunterKillerChase.Length(message.Move);
        if (_service is not INetClientGameService { NetClient: { } client } || client.HostNetId != sender
            || CombatManager.Instance?.DebugOnlyGetState() is not { } combat || !Expected(combat, message.Phase)
            || length == 0 || f.Tick < 0 || f.Tick > length || (message.Commit && f.Tick != length)
            || !Enum.IsDefined(f.Stage) || f.Wave is < 0 or > 2 || f.Age < 0 || f.Age > length
            || f.PreviousRoom is < -1 or > 5 || f.BridgeAge is < -1 or > HunterFrame.Restore
            || !f.Position.IsFinite() || !f.From.IsFinite() || !f.Aim.IsFinite()
            || !Celeste.HunterKillerMaze.Bounds.HasPoint(f.Position) || !Celeste.HunterKillerMaze.Bounds.HasPoint(f.Aim)
            || !Celeste.HunterKillerMaze.Bounds.HasPoint(f.From) || message.Seats.Length > combat.Players.Count
            || message.Seats.Any(s => !s.Valid || !combat.Players.Any(p => p.NetId == s.Player))) return;
        var box = For(message.Phase);
        if (box.Committed || f.Tick < box.LastTick || (f.Tick == box.LastTick && !message.Commit)) return;
        box.LastTick = f.Tick;
        box.Committed = message.Commit;
        box.Frames.Enqueue(message);
    }
}
