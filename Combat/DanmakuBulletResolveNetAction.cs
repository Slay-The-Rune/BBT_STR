using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;

namespace BBT_STR.Combat;

internal struct DanmakuBulletResolveNetAction : INetAction, IPacketSerializable
{
    internal DanmakuBulletHitSnapshot Hit;

    public readonly GameAction ToGameAction(Player player) => new DanmakuBulletResolveGameAction(player, Hit);

    public readonly void Serialize(PacketWriter writer) => writer.Write(Hit);

    public void Deserialize(PacketReader reader) => Hit = reader.Read<DanmakuBulletHitSnapshot>();

    public override readonly string ToString() =>
        $"DanmakuBulletResolve({Hit.Bullet}, damage={Hit.Damage}, effect={Hit.Effect})";
}
