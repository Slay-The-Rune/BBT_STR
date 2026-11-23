using System.Reflection;
using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Combat;

namespace BBT_STR.Compatibility;

/// <summary>绑定原版敌人回合的状态机和同一场战斗的结束入口。</summary>
internal sealed class EnemyTurnApi(MethodInfo moveNext, FieldInfo turn, PropertyInfo state,
    PropertyInfo cancellation, MethodInfo end)
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal static EnemyTurnApi? Current { get; } = Bind(typeof(CombatManager));
    internal MethodInfo MoveNext { get; } = moveNext;
    internal FieldInfo Turn { get; } = turn;
    internal MethodInfo End { get; } = end;

    internal static EnemyTurnApi? Bind(Type manager)
    {
        var turnType = manager.Assembly.GetType(typeof(CombatManager).Namespace + ".CombatTurnState");
        if (turnType == null || turnType.IsValueType)
            return null;

        var execute = manager.GetMethod("ExecuteEnemyTurn", Instance, [turnType, typeof(Func<Task>)]);
        var end = manager.GetMethod("EndEnemyTurn", Instance, [turnType]);
        var machine = execute?.GetCustomAttribute<AsyncStateMachineAttribute>()?.StateMachineType;
        var moveNext = machine?.GetMethod("MoveNext", Instance, Type.EmptyTypes);
        var turn = machine?.GetField("turnState", Instance);
        var state = turnType.GetProperty("State", Instance);
        var cancellation = turnType.GetProperty("Ct", Instance);
        if (execute?.ReturnType != typeof(Task) || end?.ReturnType != typeof(Task)
            || moveNext?.ReturnType != typeof(void) || turn?.FieldType != turnType
            || state?.GetMethod == null || !typeof(ICombatState).IsAssignableFrom(state.PropertyType)
            || cancellation?.GetMethod == null || cancellation.PropertyType != typeof(CancellationToken))
            return null;

        return new(moveNext, turn, state, cancellation, end);
    }

    internal ICombatState GetCombat(object turnState) => (ICombatState)state.GetValue(turnState)!;

    internal CancellationToken GetCancellation(object turnState) =>
        (CancellationToken)cancellation.GetValue(turnState)!;

    internal Task EndTurnAsync(CombatManager manager, object turnState) =>
        (Task)End.Invoke(manager, BindingFlags.DoNotWrapExceptions, null, [turnState], null)!;
}
