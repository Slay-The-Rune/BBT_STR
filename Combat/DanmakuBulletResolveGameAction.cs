using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;

namespace BBT_STR.Combat;

internal sealed class DanmakuBulletResolveGameAction(Player owner, DanmakuBulletHitSnapshot hit) : GameAction
{
    internal DanmakuBulletHitSnapshot Hit { get; } = hit;

    public override ulong OwnerId => owner.NetId;

    public override GameActionType ActionType => GameActionType.Combat;

    protected override Task ExecuteAction() => DanmakuBulletResolveAction.ApplyAsync(owner, Hit);

    public override INetAction ToNetAction() => new DanmakuBulletResolveNetAction { Hit = Hit };
}
