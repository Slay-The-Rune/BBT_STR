using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;

namespace BBT_STR.Combat;

/// <summary>多人全员死亡：主机向仍在线的玩家广播最终决策。</summary>
internal record struct DanmakuDeathDecisionResolvedMessage(uint Session, byte Choice) : INetMessage
{
    public readonly bool ShouldBroadcast => false;

    public readonly bool ShouldBuffer => false;

    public readonly NetTransferMode Mode => NetTransferMode.Reliable;

    public readonly LogLevel LogLevel => LogLevel.Debug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.WriteUInt(Session, 32);
        writer.WriteByte(Choice);
    }

    public void Deserialize(PacketReader reader) => this = new(reader.ReadUInt(32), reader.ReadByte());
}
