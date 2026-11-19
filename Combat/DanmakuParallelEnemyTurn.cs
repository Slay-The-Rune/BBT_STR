using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BBT_STR.Monsters;
using BBT_STR.Patches;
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
        Func<Task>? actionDuringEnemyTurn,
        CancellationToken cancellation)
    {
        var state = combatManager.DebugOnlyGetState();
        if (state == null || !CanContinue(combatManager, state, cancellation))
            return;

        if (actionDuringEnemyTurn != null)
            await actionDuringEnemyTurn().WaitAsync(cancellation);

        if (!CanContinue(combatManager, state, cancellation))
            return;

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
                if (!CanContinue(combatManager, state, cancellation))
                    return;
            }

            await Task.WhenAll(parallel.Select(static enemy => enemy.TakeTurn())).WaitAsync(cancellation);

            if (!CanContinue(combatManager, state, cancellation))
                return;

            await combatManager.WaitForUnpause();
            if (!CanContinue(combatManager, state, cancellation))
                return;
            await combatManager.CheckWinCondition();
            if (!CanContinue(combatManager, state, cancellation))
                return;
        }
        else
        {
            foreach (var enemy in parallel)
            {
                if (!await RunOneEnemyAsync(combatManager, state, enemy, cancellation))
                    return;
            }
        }

        foreach (var enemy in sequential)
        {
            if (!await RunOneEnemyAsync(combatManager, state, enemy, cancellation))
                return;
        }

        if (!CanContinue(combatManager, state, cancellation))
            return;

        RunManager.Instance?.ChecksumTracker.GenerateChecksum("After enemy turn end", null);
        await Sts2PrivateApi.EndEnemyTurnAsync(combatManager, turnState, cancellation);
    }

    private static async Task<bool> RunOneEnemyAsync(
        CombatManager combatManager,
        ICombatState state,
        Creature enemy,
        CancellationToken cancellation)
    {
        if (!state.ContainsCreature(enemy))
            return true;

        var node = NCombatRoom.Instance?.GetCreatureNode(enemy);
        if (node != null)
            await node.PerformIntent();
        if (!CanContinue(combatManager, state, cancellation))
            return false;

        await enemy.TakeTurn().WaitAsync(cancellation);

        if (!CanContinue(combatManager, state, cancellation))
            return false;

        await combatManager.WaitForUnpause();
        if (!CanContinue(combatManager, state, cancellation))
            return false;
        await combatManager.CheckWinCondition();
        return CanContinue(combatManager, state, cancellation);
    }

    private static bool CanContinue(CombatManager manager, ICombatState state, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        return manager.IsInProgress && ReferenceEquals(manager.DebugOnlyGetState(), state);
    }
}
