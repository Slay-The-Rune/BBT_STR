using BBT_STR.Combat;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.Settings;

namespace BBT_STR.Patches;

/// <summary>Both menus use the same general panel. Insert before its first size calculation.</summary>
[HarmonyPatch(typeof(NSettingsPanel), nameof(NSettingsPanel._Ready))]
internal static class StrSettingsPatch
{
    private static void Prefix(NSettingsPanel __instance)
    {
        if (__instance.Name != "GeneralSettings" ||
            __instance.GetNodeOrNull<VBoxContainer>("VBoxContainer") is not { } list ||
            list.GetNodeOrNull("BBT_STR_Controls") != null)
            return;

        var button = StrControlsPanel.CreateOpener();
        list.AddChild(button);
        list.MoveChild(button, 0);
    }
}

[HarmonyPatch(typeof(NGame), nameof(NGame._Input), typeof(InputEvent))]
internal static class StrControlsInputPatch
{
    private static bool Prefix(NGame __instance, InputEvent __0)
    {
        if (__0 is not InputEventKey key || !StrControlsPanel.HandleKey(key))
            return true;
        __instance.GetViewport().SetInputAsHandled();
        return false;
    }
}
