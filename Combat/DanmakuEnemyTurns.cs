using MegaCrit.Sts2.Core.Entities.Creatures;

namespace BBT_STR.Combat;

/// <summary>
/// 这一轮敌人回合里，哪些怪物的 <see cref="Creature.TakeTurn"/> 还没返回。
/// 放狗用它判断其他怪物是否还在行动。
/// </summary>
internal static class DanmakuEnemyTurns
{
    private static readonly HashSet<Creature> Active = [];

    internal static void Clear() => Active.Clear();

    internal static void Enter(Creature creature) => Active.Add(creature);

    internal static void Leave(Creature creature) => Active.Remove(creature);

    internal static bool InProgress(Creature creature) => Active.Contains(creature);

    internal static bool OthersInProgress(Creature self)
    {
        foreach (var creature in Active)
        {
            if (!ReferenceEquals(creature, self) && creature.IsAlive)
                return true;
        }

        return false;
    }
}
