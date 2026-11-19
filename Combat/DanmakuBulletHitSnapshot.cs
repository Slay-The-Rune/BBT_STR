using MegaCrit.Sts2.Core.Multiplayer.Serialization;

namespace BBT_STR.Combat;

internal enum DanmakuBulletHitEffect : byte
{
    None,
    Infection,
    Slimed,
    Vulnerable,
    Frail,
    AcidSlow,
    Wound,
}

/// <summary>使用入队时的伤害和状态数据，弹幕清场后仍能结算。</summary>
internal struct DanmakuBulletHitSnapshot : IPacketSerializable
{
    internal DanmakuBulletId Bullet;
    internal int Damage;
    internal bool ApplyDamage;
    internal bool Indestructible;
    internal DanmakuBulletHitEffect Effect;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Bullet);
        writer.WriteInt(Damage);
        writer.WriteBool(ApplyDamage);
        writer.WriteBool(Indestructible);
        writer.WriteByte((byte)Effect, 3);
    }

    public void Deserialize(PacketReader reader)
    {
        Bullet = reader.Read<DanmakuBulletId>();
        Damage = reader.ReadInt();
        ApplyDamage = reader.ReadBool();
        Indestructible = reader.ReadBool();
        Effect = (DanmakuBulletHitEffect)reader.ReadByte(3);
    }
}
