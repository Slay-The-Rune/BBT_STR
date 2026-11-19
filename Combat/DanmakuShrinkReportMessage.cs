using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;

namespace BBT_STR.Combat;

/// <summary>弹末缩小：本机上报自己的缩小百分数（含 0，表示全避）。</summary>
internal struct DanmakuShrinkReportMessage : INetMessage, IPacketSerializable
{
    internal const int HundredthsBits = 7;

    internal DanmakuCastId Cast;
    internal uint Hundredths;

    public readonly bool ShouldBroadcast => false;

    public readonly bool ShouldBuffer => false;

    public readonly NetTransferMode Mode => NetTransferMode.Reliable;

    public readonly LogLevel LogLevel => LogLevel.Debug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Cast);
        writer.WriteUInt(Hundredths, HundredthsBits);
    }

    public void Deserialize(PacketReader reader)
    {
        Cast = reader.Read<DanmakuCastId>();
        Hundredths = reader.ReadUInt(HundredthsBits);
    }
}

internal struct DanmakuShrinkResultMessage : INetMessage, IPacketSerializable
{
    internal DanmakuCastId Cast;
    internal (ulong Player, uint Hundredths)[] Results;

    public readonly bool ShouldBroadcast => false;
    public readonly bool ShouldBuffer => false;
    public readonly NetTransferMode Mode => NetTransferMode.Reliable;
    public readonly LogLevel LogLevel => LogLevel.Debug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Cast);
        writer.WriteByte(checked((byte)Results.Length));
        foreach (var (player, hundredths) in Results)
        {
            writer.WriteULong(player);
            writer.WriteUInt(hundredths, DanmakuShrinkReportMessage.HundredthsBits);
        }
    }

    public void Deserialize(PacketReader reader)
    {
        Cast = reader.Read<DanmakuCastId>();
        Results = new (ulong, uint)[reader.ReadByte()];
        for (var i = 0; i < Results.Length; i++)
            Results[i] = (reader.ReadULong(), reader.ReadUInt(DanmakuShrinkReportMessage.HundredthsBits));
    }
}
