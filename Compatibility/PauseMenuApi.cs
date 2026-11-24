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
        var matches = typeof(NPauseMenu).GetMethods(Instance)
            .Where(method => method.Name == name && method.ReturnType == returnType
                && !method.ContainsGenericParameters
                && method.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(args))
            .Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    internal static Task CloseToMenuAsync(NPauseMenu menu) =>
        (Task)CloseToMenu!.Invoke(menu, null)!;
}
