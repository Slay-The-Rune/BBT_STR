using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat.Patterns;

internal sealed class KnowledgePage(Player owner, CardModel left, CardModel right)
{
    internal Player Owner { get; } = owner;
    internal CardModel Left { get; } = left;
    internal CardModel Right { get; } = right;
    internal int? Index;
    internal CardModel? Chosen => Index switch { 0 => Left, 1 => Right, _ => null };
}

/// <summary>One decision per living reader. The choice ids must be reserved
/// in the same order on every peer before any local input is sampled.</summary>
internal sealed class KnowledgeExchange
{
    private readonly List<(Player Player, uint Id, Task<PlayerChoiceResult>? Reply)> _readers = [];
    private readonly Dictionary<ulong, int> _results = [];
    internal IReadOnlyDictionary<ulong, int> Results => _results;
    internal bool LocalDone => !_readers.Any(slot => slot.Player.Creature.IsAlive && slot.Reply == null && !_results.ContainsKey(slot.Player.NetId));

    internal KnowledgeExchange(MonsterModel enemy)
    {
        var sync = RunManager.Instance.PlayerChoiceSynchronizer;
        foreach (var player in enemy.CombatState!.Players)
        {
            if (player.Creature.IsDead) continue;
            var multi = DanmakuBulletResolveAction.UsesActionQueue;
            var id = multi ? sync.ReserveChoiceId(player) : 0;
            _readers.Add((player, id, LocalContext.IsMe(player) || !multi ? null : sync.WaitForRemoteChoice(player, id)));
        }
    }

    internal void Submit(int chosen)
    {
        foreach (var (player, id, reply) in _readers)
        {
            if (reply != null || player.Creature.IsDead || !_results.TryAdd(player.NetId, chosen)) continue;
            if (DanmakuBulletResolveAction.UsesActionQueue)
                RunManager.Instance.PlayerChoiceSynchronizer.SyncLocalChoice(player, id, PlayerChoiceResult.FromIndex(chosen));
        }
    }

    internal bool Complete()
    {
        var ready = true;
        foreach (var (player, _, reply) in _readers)
        {
            if (player.Creature.IsDead || _results.ContainsKey(player.NetId)) continue;
            if (reply == null) { ready = false; continue; }
            if (reply.IsCompletedSuccessfully && reply.Result.AsIndexOrNull() is 0 or 1)
                _results[player.NetId] = reply.Result.AsIndex();
            else if (RunManager.Instance.RunLobby is not { } lobby || lobby.PlayerIds.Contains(player.NetId))
                ready = false;
        }
        return ready;
    }
}
