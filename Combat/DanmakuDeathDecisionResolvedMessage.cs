using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;

namespace BBT_STR.Combat;

/// <summary>多人全员死亡：主机广播最终决策（多数票；平票随机）。</summary>
internal struct DanmakuDeathDecisionResolvedMessage : INetMessage, IPacketSerializable
{
    internal byte Choice;

    public readonly bool ShouldBroadcast => true;

    public readonly bool ShouldBuffer => false;

    public readonly NetTransferMode Mode => NetTransferMode.Reliable;

    public readonly LogLevel LogLevel => LogLevel.Debug;

    public readonly void Serialize(PacketWriter writer) => writer.WriteByte(Choice);

    public void Deserialize(PacketReader reader) => Choice = reader.ReadByte();
}
