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
    private readonly bool _endTakesCancellation;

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
        _endTakesCancellation = turnCancellation == null && end.GetParameters().Length == 1;
    }

    internal static EnemyTurnApi? Bind(Type manager)
    {
        var methods = manager.GetMethods(Instance)
            .Where(method => method.ReturnType == typeof(Task) && !method.ContainsGenericParameters).ToArray();
        var executes = methods.Where(method => method.Name == "ExecuteEnemyTurn").ToArray();
        var ends = methods.Where(method => method.Name == "EndEnemyTurn").ToArray();
        EnemyTurnApi? binding = null;
        foreach (var execute in executes)
        {
            var match = BindExecute(manager, execute, ends);
            if (match == null)
                continue;

            if (binding != null)
                return null;

            binding = match;
        }
        return binding;
    }

    private static EnemyTurnApi? BindExecute(Type manager, MethodInfo execute, MethodInfo[] ends)
    {
        var executeArgs = execute.GetParameters();
        if (executeArgs.Length == 2 && executeArgs[1].ParameterType == typeof(Func<Task>))
        {
            var turn = executeArgs[0].ParameterType;
            var cancellation = FindToken(turn, "Ct");
            var turnEnds = ends.Where(method => MatchesEnd(method, turn)).ToArray();
            return turn.Name == "CombatTurnState" && cancellation != null && turnEnds.Length == 1
                ? new(execute, turnEnds[0], cancellation, null, 1)
                : null;
        }

        if (executeArgs.Length != 0
            && !(executeArgs.Length == 1 && executeArgs[0].ParameterType == typeof(Func<Task>)))
            return null;

        var combatCancellation = FindToken(manager, "CombatCt");
        var legacyEnds = ends.Where(method => method.GetParameters().Length == 0
            || (combatCancellation != null && MatchesEnd(method, typeof(CancellationToken)))).ToArray();
        return legacyEnds.Length == 1
            ? new(execute, legacyEnds[0], null, combatCancellation, executeArgs.Length == 1 ? 0 : -1)
            : null;
    }

    private static bool MatchesEnd(MethodInfo method, Type type) =>
        method.GetParameters() is [{ ParameterType: var parameter }] && parameter == type;

    private static PropertyInfo? FindToken(Type type, string name)
    {
        var property = type.GetProperty(name, Instance);
        return property?.PropertyType == typeof(CancellationToken) && property.GetMethod != null ? property : null;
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
            : _endTakesCancellation ? [GetCancellation(manager, turnState)]
            : [];
        return (Task)End.Invoke(manager, args)!;
    }
}
