using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;

namespace BBT_STR.Combat;

/// <summary>多人弹幕碰撞 Resolve：全员幂等消弹 / 判伤。</summary>
internal sealed class DanmakuBulletResolveGameAction : GameAction
{
    private readonly Player _owner;

    private readonly uint _spawnIndex;

    private readonly ulong _hitterNetId;

    private readonly bool _applyDamage;

    internal uint SpawnIndex => _spawnIndex;

    internal ulong HitterNetId => _hitterNetId;

    internal bool ApplyDamage => _applyDamage;

    internal DanmakuBulletResolveGameAction(Player owner, uint spawnIndex, ulong hitterNetId, bool applyDamage)
    {
        _owner = owner;
        _spawnIndex = spawnIndex;
        _hitterNetId = hitterNetId;
        _applyDamage = applyDamage;
    }

    public override ulong OwnerId => _owner.NetId;

    public override GameActionType ActionType => GameActionType.Combat;

    protected override Task ExecuteAction() =>
        DanmakuBulletResolveAction.ApplyAsync(_spawnIndex, _hitterNetId, _applyDamage);

    public override INetAction ToNetAction() => new DanmakuBulletResolveNetAction
    {
        SpawnIndex = _spawnIndex,
        HitterNetId = _hitterNetId,
        ApplyDamage = _applyDamage,
    };

    public override string ToString() =>
        $"DanmakuBulletResolveGameAction(spawn={_spawnIndex}, hitter={_hitterNetId}, dmg={_applyDamage})";
}
