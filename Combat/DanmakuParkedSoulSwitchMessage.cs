using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>回合间更新队友头顶的实心半魂。</summary>
internal record struct DanmakuParkedSoulSwitchMessage(RunLocation Location, bool ControlsRightHalf)
    : INetMessage, IPacketSerializable
{
    public readonly bool ShouldBroadcast => true;
    public readonly bool ShouldBuffer => false;
    public readonly NetTransferMode Mode => NetTransferMode.Reliable;
    public readonly LogLevel LogLevel => LogLevel.VeryDebug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Location);
        writer.WriteBool(ControlsRightHalf);
    }

    public void Deserialize(PacketReader reader) =>
        this = new(reader.Read<RunLocation>(), reader.ReadBool());
}
