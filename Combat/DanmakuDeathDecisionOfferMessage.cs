using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace BBT_STR.Combat;

/// <summary>使用原版续局封包格式，包含模组的共享跑局数据。缺少快照时仍可投放弃票。</summary>
internal record struct DanmakuDeathDecisionOfferMessage(uint Session, RunLocation Location, SerializableRun? Save)
    : INetMessage
{
    public readonly bool ShouldBroadcast => false;
    public readonly bool ShouldBuffer => false;
    public readonly NetTransferMode Mode => NetTransferMode.Reliable;
    public readonly LogLevel LogLevel => LogLevel.Debug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.WriteUInt(Session, 32);
        writer.Write(Location);
        writer.WriteBool(Save != null);
        if (Save != null)
            writer.Write(Save);
    }

    public void Deserialize(PacketReader reader) => this = new(reader.ReadUInt(32), reader.Read<RunLocation>(),
        reader.ReadBool() ? reader.Read<SerializableRun>() : null);
}
