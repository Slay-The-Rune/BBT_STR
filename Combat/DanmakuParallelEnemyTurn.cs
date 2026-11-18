using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using BBT_STR.Monsters;
using HarmonyLib;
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
    private static readonly MethodInfo EndEnemyTurnMethod =
        AccessTools.DeclaredMethod(typeof(CombatManager), "EndEnemyTurn")
        ?? throw new InvalidOperationException("CombatManager.EndEnemyTurn not found.");

    private static readonly MethodInfo? CombatCtGetter =
        AccessTools.PropertyGetter(typeof(CombatManager), "CombatCt");

    internal static async Task ExecuteAsync(
        CombatManager combatManager,
        object? turnState,
        Func<Task>? actionDuringEnemyTurn)
    {
        var state = combatManager.DebugOnlyGetState();
        if (state == null || !combatManager.IsInProgress)
            return;

        var cancellationToken = turnState != null
            && AccessTools.PropertyGetter(turnState.GetType(), "Ct")?.Invoke(turnState, null) is CancellationToken token
            ? token
            : default;
        if (cancellationToken.IsCancellationRequested)
            return;
        if (actionDuringEnemyTurn != null)
            await actionDuringEnemyTurn();
        if (!DanmakuPhase.IsCurrentCombat(state, cancellationToken))
            return;

        DanmakuEnemyTurns.Clear();
        try
        {
            await RunEnemiesAsync(combatManager, state, turnState, cancellationToken);
        }
        finally
        {
            DanmakuEnemyTurns.Clear();
        }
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

            await Task.WhenAll(parallel.Select(static enemy => RunTrackedTurnAsync(enemy)));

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

        await combatManager.WaitForUnpause();
        if (!DanmakuPhase.IsCurrentCombat(state, cancellationToken))
            return;
        await combatManager.CheckWinCondition();
        if (!DanmakuPhase.IsCurrentCombat(state, cancellationToken))
            return;

        RunManager.Instance?.ChecksumTracker.GenerateChecksum("After enemy turn end", null);
        await InvokeEndEnemyTurnAsync(combatManager, turnState);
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

        await RunTrackedTurnAsync(enemy);

        if (!DanmakuPhase.IsCurrentCombat(state, cancellationToken))
            return false;

        await combatManager.WaitForUnpause();
        if (!DanmakuPhase.IsCurrentCombat(state, cancellationToken))
            return false;
        await combatManager.CheckWinCondition();
        return DanmakuPhase.IsCurrentCombat(state, cancellationToken);
    }

    private static async Task RunTrackedTurnAsync(Creature enemy)
    {
        DanmakuEnemyTurns.Enter(enemy);
        try
        {
            await enemy.TakeTurn();
        }
        finally
        {
            DanmakuEnemyTurns.Leave(enemy);
        }
    }

    private static Task InvokeEndEnemyTurnAsync(CombatManager combatManager, object? turnState)
    {
        var parameters = EndEnemyTurnMethod.GetParameters();
        object?[] args;
        if (parameters.Length == 0)
        {
            args = [];
        }
        else if (parameters.Length == 1)
        {
            var parameterType = parameters[0].ParameterType;
            if (parameterType.Name == "CombatTurnState")
            {
                args = [turnState];
            }
            else
            {
                object? combatCt = null;
                if (CombatCtGetter != null)
                    combatCt = CombatCtGetter.Invoke(combatManager, null);

                args = [combatCt];
            }
        }
        else
        {
            throw new InvalidOperationException(
                $"Unexpected EndEnemyTurn signature with {parameters.Length} parameters.");
        }

        return (Task)EndEnemyTurnMethod.Invoke(combatManager, args)!;
    }
}
