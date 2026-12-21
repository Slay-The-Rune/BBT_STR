using System.Reflection;
using BBT_STR.Combat;
using Godot;
using HarmonyLib;
using STS2RitsuLib.Settings;

namespace BBT_STR.Patches;

/// <summary>Attach only to our own RitsuLib rows. Keep its editor, context menu and save path intact.</summary>
[HarmonyPatch]
internal static class DanmakuBindingKeyboardPatch
{
    private static readonly MethodInfo? Create = AccessTools.DeclaredMethod(
        typeof(MultiKeyBindingModSettingsEntryDefinition), "CreateControl");

    private static bool Prepare() => DanmakuTouchControls.Mobile &&
        Create is { IsStatic: false, ReturnType: var result } && result == typeof(Control) &&
        DanmakuBindingKeyboard.Supported;

    private static MethodBase TargetMethod() => Create!;

    private static void Postfix(MultiKeyBindingModSettingsEntryDefinition __instance, Control __result)
    {
        var binding = __instance.Binding;
        if (binding.ModId != MainFile.ModId || binding.DataKey != DanmakuSettingsRegistration.DataKey)
            return;

        foreach (var child in __result.GetChildren())
            if (child is ModSettingsMultiKeyBindingControl editor)
            {
                DanmakuBindingKeyboard.Attach(editor, __instance);
                return;
            }
    }
}
