using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;

namespace BBT_STR.Combat;

/// <summary>弹末缩小：本机上报自己的缩小百分数（含 0，表示全避）。</summary>
internal struct DanmakuShrinkReportMessage : INetMessage, IPacketSerializable
{
    internal uint Hundredths;

    public readonly bool ShouldBroadcast => true;

    public readonly bool ShouldBuffer => false;

    public readonly NetTransferMode Mode => NetTransferMode.Reliable;

    public readonly LogLevel LogLevel => LogLevel.Debug;

    public readonly void Serialize(PacketWriter writer) =>
        writer.WriteUInt(Hundredths, DanmakuShrinkApplyNetAction.HundredthsBits);

    public void Deserialize(PacketReader reader) =>
        Hundredths = reader.ReadUInt(DanmakuShrinkApplyNetAction.HundredthsBits);
}
