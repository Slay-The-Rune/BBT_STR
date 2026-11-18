using System.Reflection;
using MegaCrit.Sts2.Core.Combat;

namespace BBT_STR.Compatibility;

/// <summary>在补丁安装前确定原版敌人回合的签名。</summary>
internal sealed class EnemyTurnApi
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private readonly PropertyInfo? _turnCancellation;
    private readonly PropertyInfo? _combatCancellation;
    private readonly int _actionIndex;

    internal static EnemyTurnApi? Current { get; } = Bind(typeof(CombatManager));
    internal MethodInfo Execute { get; }
    internal MethodInfo End { get; }

    private EnemyTurnApi(MethodInfo execute, MethodInfo end, PropertyInfo? turnCancellation,
        PropertyInfo? combatCancellation, int actionIndex)
    {
        Execute = execute;
        End = end;
        _turnCancellation = turnCancellation;
        _combatCancellation = combatCancellation;
        _actionIndex = actionIndex;
    }

    internal static EnemyTurnApi? Bind(Type manager)
    {
        var methods = manager.GetMethods(Instance);
        var executes = methods.Where(method => method.Name == "ExecuteEnemyTurn").ToArray();
        var ends = methods.Where(method => method.Name == "EndEnemyTurn").ToArray();
        if (executes.Length != 1 || ends.Length != 1)
            return null;

        var execute = executes[0];
        var end = ends[0];
        if (execute.ReturnType != typeof(Task) || end.ReturnType != typeof(Task))
            return null;

        var executeArgs = execute.GetParameters();
        var endArgs = end.GetParameters();
        if (executeArgs.Length == 2 && executeArgs[1].ParameterType == typeof(Func<Task>)
            && endArgs.Length == 1 && endArgs[0].ParameterType == executeArgs[0].ParameterType)
        {
            var turn = executeArgs[0].ParameterType;
            var cancellation = turn.GetProperty("Ct", Instance);
            if (turn.Name == "CombatTurnState" && cancellation?.PropertyType == typeof(CancellationToken)
                && cancellation.GetMethod != null)
                return new(execute, end, cancellation, null, 1);
        }

        if (executeArgs.Length != 0
            && !(executeArgs.Length == 1 && executeArgs[0].ParameterType == typeof(Func<Task>)))
            return null;

        var actionIndex = executeArgs.Length == 1 ? 0 : -1;
        if (endArgs.Length == 0)
            return new(execute, end, null, null, actionIndex);
        if (endArgs.Length != 1 || endArgs[0].ParameterType != typeof(CancellationToken))
            return null;

        var combatCancellation = manager.GetProperty("CombatCt", Instance);
        return combatCancellation?.PropertyType == typeof(CancellationToken) && combatCancellation.GetMethod != null
            ? new(execute, end, null, combatCancellation, actionIndex)
            : null;
    }

    internal object? GetTurnState(object[] args) => _turnCancellation == null ? null : args[0];

    internal Func<Task>? GetAction(object[] args) =>
        _actionIndex < 0 ? null : args[_actionIndex] as Func<Task>;

    internal CancellationToken GetCancellation(object manager, object? turnState) =>
        (_turnCancellation != null ? _turnCancellation.GetValue(turnState) : _combatCancellation?.GetValue(manager))
            is CancellationToken cancellation ? cancellation : default;

    internal Task EndTurnAsync(object manager, object? turnState)
    {
        object?[] args = _turnCancellation != null ? [turnState]
            : _combatCancellation != null ? [GetCancellation(manager, turnState)]
            : [];
        return (Task)End.Invoke(manager, args)!;
    }
}
