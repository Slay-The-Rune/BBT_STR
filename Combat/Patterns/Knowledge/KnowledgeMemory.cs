using Godot;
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
    internal bool Insight;
    internal bool Practised;
    internal CardModel? Card => Index switch { 0 => Left, 1 => Right, _ => null };
}

internal sealed class KnowledgeMemory
{
    internal int Power;
    internal List<KnowledgePage> Pages { get; } = [];
    internal bool Resuming;
    internal KnowledgePage? Local => Pages.FirstOrDefault(p => LocalContext.IsMe(p.Owner));
    internal Vector2[] Footsteps = [];
    internal KnowledgePalms? Palms;
    internal Vector2[] Answers = [];
}

/// <summary>All readers reserve in player order *before* the first local input.
/// Both decisions travel through the game's recorded player-choice stream.</summary>
internal sealed class KnowledgeExchange
{
    private readonly List<(Player Player, uint Id, Task<PlayerChoiceResult>? Reply)> _slots = [];

    internal KnowledgeExchange(MonsterModel enemy)
    {
        if (!DanmakuBulletResolveAction.UsesActionQueue) return;
        var sync = RunManager.Instance.PlayerChoiceSynchronizer;
        foreach (var player in enemy.CombatState!.Players)
        {
            if (player.Creature.IsDead) continue;
            var id = sync.ReserveChoiceId(player);
            _slots.Add((player, id, LocalContext.IsMe(player) ? null : sync.WaitForRemoteChoice(player, id)));
        }
    }

    internal async Task<Dictionary<ulong, int>> Collect(Player? me, int value, Func<Task> wait)
    {
        var answers = new Dictionary<ulong, int>();
        if (me != null && !DanmakuBulletResolveAction.UsesActionQueue && me.Creature.IsAlive)
            answers[me.NetId] = value;
        // A spectator can still be LocalContext.GetMe. Never let a dead reader
        // insert a private, unreserved result into only one copy of the plan.
        foreach (var slot in _slots)
        {
            if (slot.Player != me || slot.Reply != null) continue;
            answers[slot.Player.NetId] = value;
            RunManager.Instance.PlayerChoiceSynchronizer.SyncLocalChoice(slot.Player, slot.Id, PlayerChoiceResult.FromIndex(value));
        }
        foreach (var (player, _, reply) in _slots)
        {
            if (reply == null) continue;
            while (!reply.IsCompleted && Connected(player))
                await wait();
            if (reply.IsCompletedSuccessfully && (await reply).AsIndexOrNull() is { } choice)
                answers[player.NetId] = choice;
        }
        return answers;
    }

    internal static bool Connected(Player player) => !DanmakuBulletResolveAction.UsesActionQueue ||
        RunManager.Instance.RunLobby is not { } lobby || lobby.PlayerIds.Contains(player.NetId);
}
