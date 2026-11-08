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
/// 多名存活弹幕怪的敌人回合：先各自播意图，再并行 <see cref="Creature.TakeTurn"/>，
/// 使多份 <see cref="DanmakuPhase"/> 同框同时跑 pattern（如密林爬虫）。
/// </summary>
internal static class DanmakuParallelEnemyTurn
{
    private static readonly MethodInfo EndEnemyTurnMethod =
        AccessTools.DeclaredMethod(typeof(CombatManager), "EndEnemyTurn")
        ?? throw new InvalidOperationException("CombatManager.EndEnemyTurn not found.");

    private static readonly MethodInfo? CombatCtGetter =
        AccessTools.PropertyGetter(typeof(CombatManager), "CombatCt");

    internal static bool ShouldParallelize(ICombatState? combatState)
    {
        if (combatState == null || !DanmakuCombatGate.IsDanmakuCombat(combatState))
            return false;

        var danmakuAlive = combatState.Enemies.Count(enemy =>
            enemy.IsAlive && DanmakuMonsterKinds.IsDanmakuMonster(enemy.Monster));
        return danmakuAlive >= 2;
    }

    internal static async Task ExecuteAsync(
        CombatManager combatManager,
        object? turnState,
        Func<Task>? actionDuringEnemyTurn)
    {
        var state = combatManager.DebugOnlyGetState();
        if (state == null || !combatManager.IsInProgress)
            return;

        if (actionDuringEnemyTurn != null)
            await actionDuringEnemyTurn();

        DanmakuEnemyTurns.Clear();
        try
        {
            await RunEnemiesAsync(combatManager, state, turnState);
        }
        finally
        {
            DanmakuEnemyTurns.Clear();
        }
    }

    private static async Task RunEnemiesAsync(
        CombatManager combatManager,
        ICombatState state,
        object? turnState)
    {
        var enemies = state.Enemies.ToList();
        var parallel = enemies
            .Where(enemy => state.ContainsCreature(enemy)
                && enemy.IsAlive
                && DanmakuMonsterKinds.IsDanmakuMonster(enemy.Monster))
            .ToList();
        var sequential = enemies
            .Where(enemy => state.ContainsCreature(enemy) && !parallel.Contains(enemy))
            .ToList();

        if (parallel.Count >= 2)
        {
            foreach (var enemy in parallel)
            {
                var node = NCombatRoom.Instance?.GetCreatureNode(enemy);
                if (node != null)
                    await node.PerformIntent();
            }

            await Task.WhenAll(parallel.Select(static enemy => RunTrackedTurnAsync(enemy)));

            if (!combatManager.IsInProgress)
                return;

            await combatManager.WaitForUnpause();
            await combatManager.CheckWinCondition();
            if (!combatManager.IsInProgress)
                return;
        }
        else
        {
            foreach (var enemy in parallel)
            {
                if (!await RunOneEnemyAsync(combatManager, state, enemy))
                    return;
            }
        }

        foreach (var enemy in sequential)
        {
            if (!await RunOneEnemyAsync(combatManager, state, enemy))
                return;
        }

        RunManager.Instance?.ChecksumTracker.GenerateChecksum("After enemy turn end", null);
        await DanmakuPhase.WaitUntilClearAsync();
        await InvokeEndEnemyTurnAsync(combatManager, turnState);
    }

    private static async Task<bool> RunOneEnemyAsync(
        CombatManager combatManager,
        ICombatState state,
        Creature enemy)
    {
        if (!state.ContainsCreature(enemy))
            return true;

        var node = NCombatRoom.Instance?.GetCreatureNode(enemy);
        if (node != null)
            await node.PerformIntent();

        await RunTrackedTurnAsync(enemy);

        if (!combatManager.IsInProgress)
            return false;

        await combatManager.WaitForUnpause();
        await combatManager.CheckWinCondition();
        return combatManager.IsInProgress;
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
