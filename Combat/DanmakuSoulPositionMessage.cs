using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;

namespace BBT_STR.Combat;

/// <summary>弹幕阶段 soul 位置轻量广播（仅展示，不参与碰撞）。</summary>
internal struct DanmakuSoulPositionMessage : INetMessage, IPacketSerializable
{
    internal DanmakuPhaseId Phase;
    internal uint Sequence;
    internal float PositionX;
    internal float PositionY;

    internal uint ShrinkHundredths;

    public readonly bool ShouldBroadcast => true;

    public readonly bool ShouldBuffer => false;

    public readonly NetTransferMode Mode => NetTransferMode.Unreliable;

    public readonly LogLevel LogLevel => LogLevel.VeryDebug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Phase);
        writer.WriteUInt(Sequence);
        writer.WriteFloat(PositionX);
        writer.WriteFloat(PositionY);
        writer.WriteUInt(ShrinkHundredths, DanmakuShrinkReportMessage.HundredthsBits);
    }

    public void Deserialize(PacketReader reader)
    {
        Phase = reader.Read<DanmakuPhaseId>();
        Sequence = reader.ReadUInt();
        PositionX = reader.ReadFloat();
        PositionY = reader.ReadFloat();
        ShrinkHundredths = reader.ReadUInt(DanmakuShrinkReportMessage.HundredthsBits);
    }
}

internal struct DanmakuSoulPositionSendWindow
{
    private const ulong IntervalMsec = 50;

    private ulong _nextMsec;
    private uint _sequence;

    internal bool TryStart(ulong now, out uint sequence)
    {
        sequence = _sequence;
        if (now < _nextMsec)
            return false;

        _nextMsec = now + IntervalMsec;
        sequence = ++_sequence;
        return true;
    }
}
