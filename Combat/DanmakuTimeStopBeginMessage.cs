using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;

namespace BBT_STR.Combat;

/// <summary>客户端请求时停，主机确认当前阶段消耗本次共用时停。</summary>
internal struct DanmakuTimeStopBeginMessage : INetMessage, IPacketSerializable
{
    internal DanmakuPhaseId PhaseId;
    internal ulong Activator;

    public readonly bool ShouldBroadcast => false;
    public readonly bool ShouldBuffer => false;
    public readonly NetTransferMode Mode => NetTransferMode.Reliable;
    public readonly LogLevel LogLevel => LogLevel.Debug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(PhaseId);
        writer.WriteULong(Activator);
    }

    public void Deserialize(PacketReader reader)
    {
        PhaseId = reader.Read<DanmakuPhaseId>();
        Activator = reader.ReadULong();
    }
}
