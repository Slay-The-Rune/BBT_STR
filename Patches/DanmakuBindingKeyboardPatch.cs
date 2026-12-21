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
    // The editor has no public capture-start signal. During both Add and Rebind it rebuilds
    // its buttons and focuses the recording button. Fail open if its state layout changes.
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly FieldInfo? Capturing = typeof(ModSettingsMultiKeyBindingControl).GetField("_capturing", Private);
    private static readonly FieldInfo? Index = typeof(ModSettingsMultiKeyBindingControl).GetField("_capturingIndex", Private);
    private static bool Supported => Capturing?.FieldType == typeof(bool) && Index?.FieldType == typeof(int);

    private static readonly MethodInfo? Create = AccessTools.DeclaredMethod(
        typeof(MultiKeyBindingModSettingsEntryDefinition), "CreateControl");

    private static bool Prepare() => DanmakuTouchControls.Mobile &&
        Create is { IsStatic: false, ReturnType: var result } && result == typeof(Control) &&
        Supported;

    private static MethodBase TargetMethod() => Create!;

    private static void Postfix(MultiKeyBindingModSettingsEntryDefinition __instance, Control __result)
    {
        var binding = __instance.Binding;
        if (binding.ModId != MainFile.ModId || binding.DataKey != DanmakuSettingsRegistration.DataKey)
            return;

        foreach (var child in __result.GetChildren())
            if (child is ModSettingsMultiKeyBindingControl editor)
            {
                Attach(editor, __instance);
                return;
            }
    }

    private static bool Recording(ModSettingsMultiKeyBindingControl editor) =>
        GodotObject.IsInstanceValid(editor) && !editor.IsQueuedForDeletion() && editor.IsVisibleInTree()
        && Capturing!.GetValue(editor) is true;

    private static void Attach(ModSettingsMultiKeyBindingControl editor, MultiKeyBindingModSettingsEntryDefinition entry)
    {
        DanmakuBindingKeyboard? keyboard = null;
        editor.TreeEntered += () => editor.GetViewport().GuiFocusChanged += OnFocus;
        editor.TreeExiting += () =>
        {
            editor.GetViewport().GuiFocusChanged -= OnFocus;
            keyboard?.Close();
        };

        void OnFocus(Control focus)
        {
            if (focus is not Button || !editor.IsAncestorOf(focus) || !Recording(editor)) return;
            // Let the editor finish rebuilding its child list and consuming the opening tap.
            Callable.From(() =>
            {
                if (!Recording(editor) || keyboard is { Closed: false }) return;
                var index = (int)Index!.GetValue(editor)!;
                var values = entry.Binding.Read();
                var old = index >= 0 && index < values.Count ? values[index] : null;
                keyboard = new DanmakuBindingKeyboard(editor, entry.Label.Resolve(), old, entry.AllowModifierOnly,
                    () => Recording(editor) && Index.GetValue(editor) is int current && current == index);
            }).CallDeferred();
        }
    }
}
