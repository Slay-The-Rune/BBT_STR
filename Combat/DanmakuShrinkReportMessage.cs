using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>位置区分战斗，敌人与序号区分同场施放。</summary>
internal record struct DanmakuShrinkCastId(RunLocation Location, int Round, uint Source, uint Sequence) : IPacketSerializable
{
    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Location);
        writer.WriteInt(Round);
        writer.WriteUInt(Source, 32);
        writer.WriteUInt(Sequence, 32);
    }

    public void Deserialize(PacketReader reader) =>
        this = new(reader.Read<RunLocation>(), reader.ReadInt(), reader.ReadUInt(32), reader.ReadUInt(32));
}

/// <summary>仅向主机上报施放期间的本机缩小比例。</summary>
internal struct DanmakuShrinkReportMessage(DanmakuShrinkCastId id, uint hundredths) : INetMessage, IPacketSerializable
{
    internal DanmakuShrinkCastId Id = id;
    internal uint Hundredths = hundredths;

    public readonly bool ShouldBroadcast => false;
    public readonly bool ShouldBuffer => false;
    public readonly NetTransferMode Mode => NetTransferMode.Reliable;
    public readonly LogLevel LogLevel => LogLevel.Debug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Id);
        writer.WriteUInt(Hundredths, DanmakuShrinkApplyNetAction.HundredthsBits);
    }

    public void Deserialize(PacketReader reader)
    {
        Id = reader.Read<DanmakuShrinkCastId>();
        Hundredths = reader.ReadUInt(DanmakuShrinkApplyNetAction.HundredthsBits);
    }
}

internal readonly record struct DanmakuShrinkResultEntry(ulong PlayerId, uint Hundredths);

/// <summary>主机按玩家编号排序后广播的一次完整结算。</summary>
internal struct DanmakuShrinkResultMessage(DanmakuShrinkCastId id, DanmakuShrinkResultEntry[] entries)
    : INetMessage, IPacketSerializable
{
    internal DanmakuShrinkCastId Id = id;
    internal DanmakuShrinkResultEntry[] Entries = entries;

    public readonly bool ShouldBroadcast => false;
    public readonly bool ShouldBuffer => false;
    public readonly NetTransferMode Mode => NetTransferMode.Reliable;
    public readonly LogLevel LogLevel => LogLevel.Debug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Id);
        writer.WriteUInt((uint)Entries.Length, 8);
        foreach (var entry in Entries)
        {
            writer.WriteULong(entry.PlayerId, 64);
            writer.WriteUInt(entry.Hundredths, DanmakuShrinkApplyNetAction.HundredthsBits);
        }
    }

    public void Deserialize(PacketReader reader)
    {
        Id = reader.Read<DanmakuShrinkCastId>();
        Entries = new DanmakuShrinkResultEntry[reader.ReadUInt(8)];
        for (var i = 0; i < Entries.Length; i++)
            Entries[i] = new(reader.ReadULong(64), reader.ReadUInt(DanmakuShrinkApplyNetAction.HundredthsBits));
    }
}
