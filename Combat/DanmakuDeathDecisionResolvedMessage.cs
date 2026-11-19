using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;

namespace BBT_STR.Combat;

/// <summary>多人全员死亡：主机确认本场战斗的放弃决策。</summary>
internal struct DanmakuDeathDecisionResolvedMessage : INetMessage, IPacketSerializable
{
    internal DanmakuCombatId Combat;

    public readonly bool ShouldBroadcast => false;

    public readonly bool ShouldBuffer => false;

    public readonly NetTransferMode Mode => NetTransferMode.Reliable;

    public readonly LogLevel LogLevel => LogLevel.Debug;

    public readonly void Serialize(PacketWriter writer) => writer.Write(Combat);

    public void Deserialize(PacketReader reader) => Combat = reader.Read<DanmakuCombatId>();
}
