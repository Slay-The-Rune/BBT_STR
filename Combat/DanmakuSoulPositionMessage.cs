using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;

namespace BBT_STR.Combat;

/// <summary>Final room-space coordinates belong to the sender. No display scale or tutorial state travels.</summary>
internal record struct DanmakuRoomExitMessage(DanmakuNetworkPhaseId Phase, float X, float Y)
    : INetMessage, IPacketSerializable
{
    public readonly bool ShouldBroadcast => true;
    public readonly bool ShouldBuffer => false;
    public readonly NetTransferMode Mode => NetTransferMode.Reliable;
    public readonly LogLevel LogLevel => LogLevel.VeryDebug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Phase);
        writer.WriteFloat(X);
        writer.WriteFloat(Y);
    }

    public void Deserialize(PacketReader reader) =>
        this = new(reader.Read<DanmakuNetworkPhaseId>(), reader.ReadFloat(), reader.ReadFloat());
}

/// <summary>弹幕阶段 soul 位置轻量广播（仅展示，不参与碰撞）。</summary>
internal struct DanmakuSoulPositionMessage : INetMessage, IPacketSerializable
{
    internal DanmakuNetworkPhaseId Phase;
    internal uint Sequence;

    internal float PositionX;

    internal float PositionY;

    internal uint ShrinkHundredths;
    internal bool ControlsRightHalf;

    public readonly bool ShouldBroadcast => true;

    public readonly bool ShouldBuffer => false;

    public readonly NetTransferMode Mode => NetTransferMode.Unreliable;

    public readonly LogLevel LogLevel => LogLevel.VeryDebug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Phase);
        writer.WriteUInt(Sequence, 32);
        writer.WriteFloat(PositionX);
        writer.WriteFloat(PositionY);
        writer.WriteUInt(ShrinkHundredths, DanmakuShrinkApplyNetAction.HundredthsBits);
        writer.WriteBool(ControlsRightHalf);
    }

    public void Deserialize(PacketReader reader)
    {
        Phase = reader.Read<DanmakuNetworkPhaseId>();
        Sequence = reader.ReadUInt(32);
        PositionX = reader.ReadFloat();
        PositionY = reader.ReadFloat();
        ShrinkHundredths = reader.ReadUInt(DanmakuShrinkApplyNetAction.HundredthsBits);
        ControlsRightHalf = reader.ReadBool();
    }
}
