using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;

namespace BBT_STR.Combat;

/// <summary>多人弹末缩小：owner 为自己上报的缩小比例，全员幂等施加。</summary>
internal sealed class DanmakuShrinkApplyGameAction : GameAction
{
    private readonly Player _owner;

    private readonly uint _shrinkHundredths;

    internal DanmakuShrinkApplyGameAction(Player owner, uint shrinkHundredths)
    {
        _owner = owner;
        _shrinkHundredths = shrinkHundredths;
    }

    public override ulong OwnerId => _owner.NetId;

    public override GameActionType ActionType => GameActionType.Combat;

    protected override Task ExecuteAction() =>
        DanmakuShrinkPowerScaling.ApplyFromNetworkAsync(_owner, _shrinkHundredths);

    public override INetAction ToNetAction() => new DanmakuShrinkApplyNetAction
    {
        ShrinkHundredths = _shrinkHundredths,
    };

    public override string ToString() =>
        $"DanmakuShrinkApplyGameAction(owner={_owner.NetId}, hundredths={_shrinkHundredths})";
}
