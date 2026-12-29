using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;

namespace BBT_STR.Combat;

internal enum DanmakuHitEffect : byte
{
    None, Infection, Slime, Vulnerable, Frail, Acid, Wound, RubyFist, WoundWithoutPreview, Weak, LouseWeb, Toxic,
    ByrdonisEgg = 12,
    HopperTheft = 13, // Preserve the wire value from Hive.
    ByrdonisDashWall = 14,
    SludgeOil = 15,
}

/// <summary>玩家提交自己检测到的命中。结算不依赖接收端是否仍有弹体。</summary>
internal record struct DanmakuBulletResolveNetAction(
    DanmakuBulletKey Bullet,
    int Round,
    uint Attacker,
    int Damage,
    int Constrict,
    DanmakuHitEffect Effect,
    bool ApplyDamage,
    bool Consumes) : INetAction, IPacketSerializable
{
    internal const string WeakSpitTypeId = "bowlbug_silk_spit";
    internal const string SludgeOilTypeId = "sludge_spinner_oil";

    internal bool SafeConsume => Consumes && !ApplyDamage;

    internal static DanmakuHitEffect EffectFor(DanmakuBullet bullet) => bullet.TypeId switch
    {
        DanmakuMaggotBullet.TypeId => DanmakuHitEffect.Infection,
        DanmakuSlimeGoopBullet.TypeId when DanmakuSlimeGoopBullet.IsStatus(bullet) => DanmakuHitEffect.Slime,
        DanmakuFlyconidSporeBullet.TypeId when bullet.FlyconidSporeRuntime?.Kind == DanmakuFlyconidSporeKind.Vulnerable
            => DanmakuHitEffect.Vulnerable,
        DanmakuFlyconidSporeBullet.TypeId when bullet.FlyconidSporeRuntime?.Kind == DanmakuFlyconidSporeKind.Frail
            => DanmakuHitEffect.Frail,
        DanmakuAcidGoopBullet.TypeId => DanmakuHitEffect.Acid,
        DanmakuKnightToothBullet.TypeId when bullet.KnightToothRuntime is { PreviewWound: false }
            => DanmakuHitEffect.WoundWithoutPreview,
        DanmakuKnightToothBullet.TypeId => DanmakuHitEffect.Wound,
        DanmakuRubyRaiderBullets.FistTypeId => DanmakuHitEffect.RubyFist,
        WeakSpitTypeId => DanmakuHitEffect.Weak,
        SludgeOilTypeId => DanmakuHitEffect.SludgeOil,
        DanmakuLouseWebHit.TypeId => DanmakuHitEffect.LouseWeb,
        Patterns.DanmakuMyteProjectiles.BubbleTypeId
            or Patterns.DanmakuMyteProjectiles.DropTypeId
            or Patterns.DanmakuMyteProjectiles.PuddleTypeId => DanmakuHitEffect.Toxic,
        _ => DanmakuHitEffect.None,
    };

    public readonly GameAction ToGameAction(Player player) => new DanmakuBulletResolveGameAction(player, this);

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Bullet);
        writer.WriteInt(Round);
        writer.WriteUInt(Attacker, 32);
        writer.WriteInt(Damage);
        writer.WriteInt(Constrict);
        writer.WriteByte((byte)Effect);
        writer.WriteBool(ApplyDamage);
        writer.WriteBool(Consumes);
    }

    public void Deserialize(PacketReader reader) => this = new(
        reader.Read<DanmakuBulletKey>(), reader.ReadInt(), reader.ReadUInt(32),
        reader.ReadInt(), reader.ReadInt(), (DanmakuHitEffect)reader.ReadByte(),
        reader.ReadBool(), reader.ReadBool());
}
