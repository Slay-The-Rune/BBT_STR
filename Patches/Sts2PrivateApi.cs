using System.Reflection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.PauseMenu;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.TestSupport;

namespace BBT_STR.Patches;

/// <summary>集中绑定不同游戏版本间变化的战斗及菜单接口。</summary>
internal static class Sts2PrivateApi
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal static readonly MethodInfo? SaveAndQuit = Find(typeof(NPauseMenu), "OnSaveAndQuitButtonPressed", typeof(void), typeof(NButton));
    internal static readonly MethodInfo? ClosePauseMenu = Find(typeof(NPauseMenu), "CloseToMenu", typeof(Task));

    private sealed record EnemyTurnBinding(MethodInfo Execute, MethodInfo End, MethodInfo? CancellationGetter, bool HasTurnState);

    private static readonly EnemyTurnBinding? EnemyTurn = BindEnemyTurn();
    internal static MethodInfo? ExecuteEnemyTurn => EnemyTurn?.Execute;

    private static readonly PropertyInfo? RunCardSelectors = typeof(RunManager).GetProperty("CardSelectorStack");
    private static readonly MethodInfo? PlayerCardSelector = RunCardSelectors?.PropertyType.GetMethod("GetSelector", [typeof(Player)]);
    private static readonly PropertyInfo? StackLocalSelector = RunCardSelectors?.PropertyType.GetProperty("LocalSelector");
    private static readonly PropertyInfo? GlobalCardSelector = typeof(CardSelectCmd).GetProperty("Selector");
    private static readonly MethodInfo? RunAchievementLock = typeof(RunState).Assembly
        .GetType("MegaCrit.Sts2.Core.Helpers.GameModeHelper")?.GetMethod("AreAchievementsAndEpochsLockedForRun");

    internal static void CheckCompatibility()
    {
        if (EnemyTurn == null)
            MainFile.Logger.Warn("Unsupported CombatManager enemy-turn signatures. Parallel danmaku enemy turns are disabled.");
        if (SaveAndQuit == null)
            MainFile.Logger.Warn("Unsupported pause save-and-quit signature. The moss room will use the game's pause menu.");
        if (ClosePauseMenu == null)
            MainFile.Logger.Warn("Unsupported CloseToMenu signature. Moss saves will use the public menu return.");
    }

    internal static (object? TurnState, Func<Task>? DuringTurn, CancellationToken Cancellation) ReadEnemyTurn(
        CombatManager manager, object[] args)
    {
        var binding = EnemyTurn!;
        var turnState = binding.HasTurnState ? args[0] : null;
        var action = args[binding.HasTurnState ? 1 : 0] as Func<Task>;
        var value = binding.CancellationGetter?.Invoke(turnState ?? manager, null);
        return (turnState, action, value is CancellationToken token ? token : default);
    }

    internal static Task EndEnemyTurnAsync(CombatManager manager, object? turnState, CancellationToken token)
    {
        var binding = EnemyTurn!;
        object?[] args = binding.HasTurnState ? [turnState]
            : binding.End.GetParameters().Length == 0 ? [] : [token];
        return (Task)binding.End.Invoke(manager, args)!;
    }

    internal static Task ClosePauseMenuAsync(NPauseMenu menu) => ClosePauseMenu != null
        ? (Task)ClosePauseMenu.Invoke(menu, null)!
        : NGame.Instance?.ReturnToMainMenu() ?? Task.CompletedTask;

    internal static ICardSelector? GetCardSelector(Player player)
    {
        if (RunCardSelectors?.GetValue(RunManager.Instance) is { } stack)
            return (PlayerCardSelector?.Invoke(stack, [player]) ?? StackLocalSelector?.GetValue(stack)) as ICardSelector;
        return GlobalCardSelector?.GetValue(null) as ICardSelector;
    }

    internal static bool IsAchievementLocked(RunState run) =>
        RunAchievementLock?.Invoke(null, [run]) is bool locked ? locked : run.GameMode != GameMode.Standard;

    private static EnemyTurnBinding? BindEnemyTurn()
    {
        var manager = typeof(CombatManager);
        var turnState = manager.Assembly.GetType("MegaCrit.Sts2.Core.Combat.CombatTurnState");
        if (turnState != null
            && Find(manager, "ExecuteEnemyTurn", typeof(Task), turnState, typeof(Func<Task>)) is { } executeWithState
            && Find(manager, "EndEnemyTurn", typeof(Task), turnState) is { } endWithState
            && FindCancellationGetter(turnState, "Ct") is { } stateCancellation)
            return new EnemyTurnBinding(executeWithState, endWithState, stateCancellation, true);

        var execute = Find(manager, "ExecuteEnemyTurn", typeof(Task), typeof(Func<Task>));
        if (execute == null)
            return null;

        var cancellation = FindCancellationGetter(manager, "CombatCt");
        var end = Find(manager, "EndEnemyTurn", typeof(Task));
        if (end == null && cancellation != null)
            end = Find(manager, "EndEnemyTurn", typeof(Task), typeof(CancellationToken));
        return end != null ? new EnemyTurnBinding(execute, end, cancellation, false) : null;
    }

    private static MethodInfo? Find(Type type, string name, Type result, params Type[] parameters)
    {
        var method = type.GetMethod(name, Instance, binder: null, parameters, modifiers: null);
        return method?.ReturnType == result ? method : null;
    }

    private static MethodInfo? FindCancellationGetter(Type type, string name)
    {
        var property = type.GetProperty(name, Instance);
        return property?.PropertyType == typeof(CancellationToken) ? property.GetGetMethod(nonPublic: true) : null;
    }
}
