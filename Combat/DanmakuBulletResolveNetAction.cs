using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;

namespace BBT_STR.Combat;

/// <summary>弹幕碰撞 Resolve 的网络载荷。</summary>
internal struct DanmakuBulletResolveNetAction : INetAction, IPacketSerializable
{
    internal const int SpawnIndexBits = 16;

    internal uint SpawnIndex;

    internal ulong HitterNetId;

    internal bool ApplyDamage;

    public GameAction ToGameAction(Player player) =>
        new DanmakuBulletResolveGameAction(player, SpawnIndex, HitterNetId, ApplyDamage);

    public void Serialize(PacketWriter writer)
    {
        writer.WriteUInt(SpawnIndex, SpawnIndexBits);
        writer.WriteULong(HitterNetId, 64);
        writer.WriteBool(ApplyDamage);
    }

    public void Deserialize(PacketReader reader)
    {
        SpawnIndex = reader.ReadUInt(SpawnIndexBits);
        HitterNetId = reader.ReadULong(64);
        ApplyDamage = reader.ReadBool();
    }

    public override readonly string ToString() =>
        $"DanmakuBulletResolve(spawn={SpawnIndex}, hitter={HitterNetId}, dmg={ApplyDamage})";
}
