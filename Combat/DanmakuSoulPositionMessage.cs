using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;

namespace BBT_STR.Combat;

/// <summary>弹幕阶段 soul 位置轻量广播（仅展示，不参与碰撞）。</summary>
internal struct DanmakuSoulPositionMessage : INetMessage, IPacketSerializable
{
    internal const int PositionBits = 12;

    internal const float PositionMaxPx = 400f;

    internal ushort PositionTenthsX;

    internal ushort PositionTenthsY;

    internal uint ShrinkHundredths;

    public readonly bool ShouldBroadcast => true;

    public readonly bool ShouldBuffer => false;

    public readonly NetTransferMode Mode => NetTransferMode.Unreliable;

    public readonly LogLevel LogLevel => LogLevel.VeryDebug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.WriteUShort(PositionTenthsX, PositionBits);
        writer.WriteUShort(PositionTenthsY, PositionBits);
        writer.WriteUInt(ShrinkHundredths, DanmakuShrinkApplyNetAction.HundredthsBits);
    }

    public void Deserialize(PacketReader reader)
    {
        PositionTenthsX = reader.ReadUShort(PositionBits);
        PositionTenthsY = reader.ReadUShort(PositionBits);
        ShrinkHundredths = reader.ReadUInt(DanmakuShrinkApplyNetAction.HundredthsBits);
    }
}
