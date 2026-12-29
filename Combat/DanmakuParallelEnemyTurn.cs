using System.Runtime.CompilerServices;
using BBT_STR.Compatibility;
using BBT_STR.Monsters;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>把同框敌人作为一项交给原版循环，并在原版校验前收齐命中。</summary>
internal static class DanmakuParallelEnemyTurn
{
    internal const string ChecksumContext = "After enemy turn end";

    // 原版每场战斗只有一个回合循环。每次取敌人快照覆盖计划，战斗卸载后旧状态可回收。
    private static readonly ConditionalWeakTable<object, TurnPlan> Plans = new();

    internal static List<Creature> Snapshot(IEnumerable<Creature> enemies, object turnState)
    {
        var snapshot = enemies.ToList();
        Plans.Remove(turnState);
        var api = EnemyTurnApi.Current!;
        var combat = api.GetCombat(turnState);
        if (!DanmakuCombatGate.IsDanmakuCombat(combat))
            return snapshot;

        DanmakuKinTurn.Snapshot(combat);
        var headbutt = snapshot.Any(enemy => enemy.IsAlive && DanmakuMonsterKinds.IsBowlbugHeadbutt(enemy.Monster));
        var parallel = snapshot.Where(enemy => enemy.IsAlive && !DanmakuMonsterKinds.NeedsOwnTurn(enemy.Monster)
            && (DanmakuMonsterKinds.IsDanmakuMonster(enemy.Monster)
            || (headbutt && DanmakuMonsterKinds.IsSlumberingBeetle(enemy.Monster)))).ToArray();
        Plans.Add(turnState, new(combat, api.GetCancellation(turnState), parallel));
        if (parallel.Length < 2)
            return snapshot;

        return [parallel[0], .. snapshot.Where(enemy => !parallel.Contains(enemy))];
    }

    internal static Task TakeTurnAsync(Creature enemy, object turnState)
    {
        if (!Plans.TryGetValue(turnState, out var plan))
            return enemy.TakeTurn();
        if (!DanmakuPhase.IsCurrentCombat(plan.Combat, plan.Cancellation))
            return Task.CompletedTask;

        return plan.Parallel.Length >= 2 && ReferenceEquals(plan.Parallel[0], enemy)
            ? RunParallelAsync(plan)
            : RunTrackedAsync(plan.Combat, enemy);
    }

    private static async Task RunParallelAsync(TurnPlan plan)
    {
        // 原版循环已播放第一个敌人的意图，其余成员在同框出招前播放。
        foreach (var enemy in plan.Parallel.Skip(1))
        {
            if (plan.Combat.ContainsCreature(enemy) && enemy.IsAlive
                && NCombatRoom.Instance?.GetCreatureNode(enemy) is { } node)
                await node.PerformIntent();
            if (!DanmakuPhase.IsCurrentCombat(plan.Combat, plan.Cancellation))
                return;
        }

        await Task.WhenAll(plan.Parallel.Where(enemy => plan.Combat.ContainsCreature(enemy) && enemy.IsAlive)
            .Select(enemy => RunTrackedAsync(plan.Combat, enemy)));
    }

    private static async Task RunTrackedAsync(ICombatState combat, Creature enemy)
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

    internal static async Task FinishAsync(CombatManager manager, object turnState)
    {
        var api = EnemyTurnApi.Current!;
        var combat = api.GetCombat(turnState);
        var cancellation = api.GetCancellation(turnState);
        if (!DanmakuPhase.IsCurrentCombat(combat, cancellation))
            return;

        var isDanmakuTurn = Plans.Remove(turnState);
        if (isDanmakuTurn || !DanmakuPhase.IsSettled || DanmakuBulletNetworkState.HasPending(combat))
        {
            if (!await DanmakuPhase.WaitUntilClearAsync(combat, cancellation)
                || !await DanmakuTurnSettlementSync.WaitAsync(combat, cancellation))
                return;

            // 结算期间入队的最后一发命中可能结束战斗。
            await manager.WaitForUnpause();
            if (!DanmakuPhase.IsCurrentCombat(combat, cancellation))
                return;
            await manager.CheckWinCondition();
            if (!DanmakuPhase.IsCurrentCombat(combat, cancellation))
                return;
        }

        RunManager.Instance!.ChecksumTracker.GenerateChecksum(ChecksumContext, null);
        await api.EndTurnAsync(manager, turnState);
    }

    private sealed record TurnPlan(ICombatState Combat, CancellationToken Cancellation, Creature[] Parallel);
}
