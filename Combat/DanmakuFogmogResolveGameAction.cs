using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;

namespace BBT_STR.Combat;

/// <summary>雾菇独立载荷。来源会话、命中编号、基础伤害及接受时的伤害决定均为只读。</summary>
internal sealed class DanmakuFogmogResolveGameAction(
    Player owner, DanmakuFogmogHitSession session, uint index, uint damage, bool applyDamage, bool end = false) : GameAction
{
    public override ulong OwnerId => owner.NetId;
    public override GameActionType ActionType => GameActionType.Combat;

    protected override Task ExecuteAction() => end
        ? session.MarkEndAsync(owner, index, damage, applyDamage)
        : session.ApplyHitAsync(owner, index, damage, applyDamage);

    public override INetAction ToNetAction() => new DanmakuFogmogResolveNetAction
    {
        SourceId = session.SourceId, Sequence = session.Sequence,
        Index = index, Damage = damage, ApplyDamage = applyDamage, End = end,
    };
}

/// <summary>新载荷仅用于雾菇；既有敌人的 DanmakuBulletResolveNetAction 格式保持不变。</summary>
internal struct DanmakuFogmogResolveNetAction : INetAction, IPacketSerializable
{
    internal uint SourceId;
    internal uint Sequence;
    internal uint Index;
    internal uint Damage;
    internal bool ApplyDamage;
    internal bool End;

    public GameAction ToGameAction(Player player)
    {
        var combat = player.Creature.CombatState
            ?? throw new InvalidOperationException("雾菇网络动作缺少所属战斗。");
        return new DanmakuFogmogResolveGameAction(player,
            DanmakuFogmogHitSession.Get(combat, SourceId, Sequence),
            Index, Damage, ApplyDamage, End);
    }

    public void Serialize(PacketWriter writer)
    {
        writer.WriteUInt(SourceId, 32);
        writer.WriteUInt(Sequence, 32);
        writer.WriteUInt(Index, 32);
        writer.WriteUInt(Damage, 32);
        writer.WriteBool(ApplyDamage);
        writer.WriteBool(End);
    }

    public void Deserialize(PacketReader reader)
    {
        SourceId = reader.ReadUInt(32);
        Sequence = reader.ReadUInt(32);
        Index = reader.ReadUInt(32);
        Damage = reader.ReadUInt(32);
        ApplyDamage = reader.ReadBool();
        End = reader.ReadBool();
    }
}
