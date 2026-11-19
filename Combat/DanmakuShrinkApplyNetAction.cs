using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;

namespace BBT_STR.Combat;

/// <summary>弹末缩小结算：本机上报自己的缩小比例，全员施加同一 <c>ShrinkPower</c>。</summary>
internal struct DanmakuShrinkApplyNetAction : INetAction, IPacketSerializable
{
    internal uint ShrinkHundredths;

    public GameAction ToGameAction(Player player) =>
        new DanmakuShrinkApplyGameAction(player, ShrinkHundredths);

    public void Serialize(PacketWriter writer) =>
        writer.WriteUInt(ShrinkHundredths, DanmakuShrinkReportMessage.HundredthsBits);

    public void Deserialize(PacketReader reader) =>
        ShrinkHundredths = reader.ReadUInt(DanmakuShrinkReportMessage.HundredthsBits);

    public override readonly string ToString() =>
        $"DanmakuShrinkApply(hundredths={ShrinkHundredths})";
}
