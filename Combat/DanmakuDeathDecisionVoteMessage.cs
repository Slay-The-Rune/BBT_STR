using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;

namespace BBT_STR.Combat;

/// <summary>提交或更改选择。快照回执只发给主机，不参与计票。</summary>
internal record struct DanmakuDeathDecisionVoteMessage(uint Session, byte Choice) : INetMessage
{
    internal const byte Retry = (byte)DanmakuDeathDecisionPopup.Choice.Retry;
    internal const byte GiveUp = (byte)DanmakuDeathDecisionPopup.Choice.GiveUp;
    internal const byte Ready = 2;
    internal const byte Unavailable = 3;

    public readonly bool ShouldBroadcast => Choice is Retry or GiveUp;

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
