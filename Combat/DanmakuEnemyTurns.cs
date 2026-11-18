using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;

namespace BBT_STR.Combat;

/// <summary>
/// 这一轮敌人回合里，哪些怪物的 <see cref="Creature.TakeTurn"/> 还没返回。
/// 放狗用它判断其他怪物是否还在行动。
/// </summary>
internal static class DanmakuEnemyTurns
{
    private static readonly ConditionalWeakTable<ICombatState, HashSet<Creature>> Active = new();

    internal static void Enter(ICombatState combat, Creature creature) =>
        Active.GetOrCreateValue(combat).Add(creature);

    internal static void Leave(ICombatState combat, Creature creature)
    {
        if (Active.TryGetValue(combat, out var active))
            active.Remove(creature);
    }

    internal static bool InProgress(Creature creature) =>
        creature.CombatState is { } combat && Active.TryGetValue(combat, out var active)
        && active.Contains(creature);

    internal static bool OthersInProgress(Creature self)
    {
        if (self.CombatState is not { } combat || !Active.TryGetValue(combat, out var active))
            return false;

        foreach (var creature in active)
        {
            if (!ReferenceEquals(creature, self) && creature.IsAlive)
                return true;
        }

        return false;
    }
}
