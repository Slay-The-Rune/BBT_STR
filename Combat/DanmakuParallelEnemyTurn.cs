using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BBT_STR.Compatibility;
using BBT_STR.Monsters;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>
/// 弹幕战在清框后校验并结束敌人回合。多名弹幕怪可以在同框并行行动。
/// </summary>
internal static class DanmakuParallelEnemyTurn
{
    internal static async Task ExecuteAsync(
        CombatManager combatManager,
        object? turnState,
        Func<Task>? actionDuringEnemyTurn)
    {
        var state = combatManager.DebugOnlyGetState();
        if (state == null || !combatManager.IsInProgress || EnemyTurnApi.Current is not { } api)
            return;

        var cancellationToken = api.GetCancellation(combatManager, turnState);
        if (cancellationToken.IsCancellationRequested)
            return;
        if (actionDuringEnemyTurn != null)
            await actionDuringEnemyTurn();
        if (!DanmakuPhase.IsCurrentCombat(state, cancellationToken))
            return;

        await RunEnemiesAsync(combatManager, state, turnState, cancellationToken);
    }

    private static async Task RunEnemiesAsync(
        CombatManager combatManager,
        ICombatState state,
        object? turnState,
        CancellationToken cancellationToken)
    {
        var enemies = state.Enemies.ToList();
        var parallel = enemies
            .Where(enemy => state.ContainsCreature(enemy)
                && enemy.IsAlive
                && DanmakuMonsterKinds.IsDanmakuMonster(enemy.Monster))
            .ToList();
        IEnumerable<Creature> sequential = enemies;

        if (parallel.Count >= 2)
        {
            foreach (var enemy in parallel)
            {
                var node = NCombatRoom.Instance?.GetCreatureNode(enemy);
                if (node != null)
                    await node.PerformIntent();
                if (!DanmakuPhase.IsCurrentCombat(state, cancellationToken))
                    return;
            }

            await Task.WhenAll(parallel.Select(enemy => RunTrackedTurnAsync(state, enemy)));

            if (!DanmakuPhase.IsCurrentCombat(state, cancellationToken))
                return;

            await combatManager.WaitForUnpause();
            if (!DanmakuPhase.IsCurrentCombat(state, cancellationToken))
                return;
            await combatManager.CheckWinCondition();
            if (!DanmakuPhase.IsCurrentCombat(state, cancellationToken))
                return;
            sequential = enemies.Except(parallel);
        }

        foreach (var enemy in sequential)
        {
            if (!await RunOneEnemyAsync(combatManager, state, enemy, cancellationToken))
                return;
        }

        if (!await DanmakuPhase.WaitUntilClearAsync(state, cancellationToken))
            return;
        if (!await DanmakuTurnSettlementSync.WaitAsync(state, cancellationToken))
            return;

        await combatManager.WaitForUnpause();
        if (!DanmakuPhase.IsCurrentCombat(state, cancellationToken))
            return;
        await combatManager.CheckWinCondition();
        if (!DanmakuPhase.IsCurrentCombat(state, cancellationToken))
            return;

        RunManager.Instance?.ChecksumTracker.GenerateChecksum("After enemy turn end", null);
        await EnemyTurnApi.Current!.EndTurnAsync(combatManager, turnState);
    }

    private static async Task<bool> RunOneEnemyAsync(
        CombatManager combatManager,
        ICombatState state,
        Creature enemy,
        CancellationToken cancellationToken)
    {
        if (!DanmakuPhase.IsCurrentCombat(state, cancellationToken))
            return false;
        if (!state.ContainsCreature(enemy))
            return true;

        var node = NCombatRoom.Instance?.GetCreatureNode(enemy);
        if (node != null)
            await node.PerformIntent();
        if (!DanmakuPhase.IsCurrentCombat(state, cancellationToken))
            return false;

        await RunTrackedTurnAsync(state, enemy);

        if (!DanmakuPhase.IsCurrentCombat(state, cancellationToken))
            return false;

        await combatManager.WaitForUnpause();
        if (!DanmakuPhase.IsCurrentCombat(state, cancellationToken))
            return false;
        await combatManager.CheckWinCondition();
        return DanmakuPhase.IsCurrentCombat(state, cancellationToken);
    }

    private static async Task RunTrackedTurnAsync(ICombatState combat, Creature enemy)
    {
        DanmakuEnemyTurns.Enter(combat, enemy);
        try
        {
            await enemy.TakeTurn();
        }
        finally
        {
            DanmakuEnemyTurns.Leave(combat, enemy);
        }
    }

}
