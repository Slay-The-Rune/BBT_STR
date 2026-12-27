using Godot;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    // At the last beat stop the hand and start the cyan reveal immediately.
    // Keep the action queue running until both squeeze outcomes have settled.
    // A fatal, delayed hit must not cancel an already running lesson.
    private async Task<bool> SettlePressure(KnowledgeIaido lesson)
    {
        var pending = Task.WhenAll(_contacts);
        var combat = _enemy.CombatState!;
        var round = combat.RoundNumber;
        var origin = DanmakuBulletNetworkState.PatternEmission;
        var peers = DanmakuBulletResolveAction.UsesActionQueue && origin != null;
        var reports = peers ? DanmakuBulletNetworkState.For(combat) : null;
        bool Done()
        {
            if (!pending.IsCompleted) return false;
            if (reports == null) return true;
            foreach (var player in combat.Players)
            {
                if (player.Creature.IsDead) continue;
                if (RunManager.Instance.RunLobby is { } lobby && !lobby.PlayerIds.Contains(player.NetId)) continue;
                if (!reports.HasSettled(origin!.Contact(PreludeEndSite, 0), round, player.NetId)) return false;
                for (uint i = 0; i < 2; i++)
                    if (!reports.HasSettled(origin.Contact("knowledge.press", i), round, player.NetId)) return false;
            }
            return true;
        }

        if (!Done())
        {
            var locked = _arena.SoulInputLocked;
            _arena.SoulInputLocked = true;
            _arena.SetSoulsInputEnabled(false);
            try
            {
                lesson.Present();
                while (Live && (!Done() || Paused))
                {
                    var dt = await DanmakuFrameWait.NextClampedProcessDeltaAsync();
                    if (!Live) return false;
                    lesson.AwaitHit(dt, Paused);
                }
            }
            finally
            {
                if (GodotObject.IsInstanceValid(_arena.Node) && DanmakuArenaHost.Arena == _arena)
                {
                    _arena.SoulInputLocked = locked;
                    if (Live && !Paused) _arena.SetSoulsInputEnabled(true);
                }
            }
        }
        await pending.WaitAsync(DanmakuPhase.WorkCancellation);
        return Live && combat.Players.Any(p => p.Creature.IsAlive);
    }
}
