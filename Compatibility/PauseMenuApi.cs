using System.Reflection;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.PauseMenu;

namespace BBT_STR.Compatibility;

internal static class PauseMenuApi
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal static MethodInfo? SaveAndQuit { get; } =
        Find("OnSaveAndQuitButtonPressed", typeof(void), [typeof(NButton)]);
    internal static MethodInfo? CloseToMenu { get; } =
        Find("CloseToMenu", typeof(Task), Type.EmptyTypes);

    private static MethodInfo? Find(string name, Type returnType, Type[] args)
    {
        var method = typeof(NPauseMenu).GetMethod(name, Instance, null, args, null);
        return method?.ReturnType == returnType ? method : null;
    }

    internal static Task CloseToMenuAsync(NPauseMenu menu) =>
        (Task)CloseToMenu!.Invoke(menu, null)!;
}
