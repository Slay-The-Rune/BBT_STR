using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

internal sealed class DanmakuBulletResolveGameAction(Player owner, DanmakuBulletResolveNetAction hit) : GameAction
{
    private readonly ICombatState? _combat = owner.Creature.CombatState;
    private DanmakuBulletNetworkState? _tracked;

    public override ulong OwnerId => owner.NetId;
    public override GameActionType ActionType => GameActionType.Combat;
    public override INetAction ToNetAction() => hit;

    private bool IsCurrent => _combat != null
        && CombatManager.Instance is { IsInProgress: true } manager
        && ReferenceEquals(manager.DebugOnlyGetState(), _combat)
        && RunManager.Instance?.DebugOnlyGetState()?.RunLocation == hit.Bullet.Cast.Location;

    internal void TrackAccepted()
    {
        if (IsCurrent && _tracked == null)
        {
            _tracked = DanmakuBulletNetworkState.For(_combat!);
            _tracked.Accept(hit.Bullet, hit.SafeConsume);
        }
    }

    protected override async Task ExecuteAction()
    {
        try
        {
            if (IsCurrent)
                await DanmakuBulletResolveAction.ApplyAsync(_combat!, owner, hit);
        }
        finally
        {
            FinishTracking();
        }
    }

    protected override void CancelAction() => FinishTracking();

    private void FinishTracking()
    {
        if (IsCurrent)
            DanmakuBulletNetworkState.For(_combat!).ClearRequest(hit.Bullet, hit.Round, owner.NetId);

        _tracked?.Finish(hit.Bullet, hit.SafeConsume);
        _tracked = null;
    }
}
