using System.Reflection;
using BBT_STR.Achievements;
using BBT_STR.Compatibility;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.PauseMenu;

namespace BBT_STR.Patches;

[HarmonyPatch(typeof(NPauseMenu), nameof(NPauseMenu._Ready))]
internal static class StrAchievementPauseMenuPatch
{
    internal const string ButtonName = "BBT_STR_GalleryButton";

    private const string GrownMeta = "BBT_STR_GalleryGrown";

    [HarmonyPostfix]
    private static void Postfix(NPauseMenu __instance)
    {
        StrAchievementLoc.EnsureLocaleHooked();
        StrAchievementRuntime.Ensure();

        var container = __instance.GetNodeOrNull<Control>("%ButtonContainer");
        var settings = container?.GetNodeOrNull<NPauseMenuButton>("Settings");
        var compendium = container?.GetNodeOrNull<NPauseMenuButton>("Compendium");
        if (container == null || settings == null || compendium == null)
            return;

        if (container.GetNodeOrNull<NPauseMenuButton>(ButtonName) != null)
            return;

        var gallery = settings.Duplicate((int)(Node.DuplicateFlags.Groups | Node.DuplicateFlags.Scripts))
            as NPauseMenuButton;
        if (gallery == null)
            return;

        gallery.Name = ButtonName;
        gallery.Visible = true;
        DuplicateLocalMaterial(gallery);
        container.AddChild(gallery);
        container.MoveChild(gallery, settings.GetIndex() + 1);
        GrowPanelForExtraButton(__instance, gallery);
        DisconnectReleased(gallery);
        gallery.Connect(
            NClickableControl.SignalName.Released,
            Callable.From<NButton>(_ => StrAchievementGallery.OpenFromPause(__instance)));

        ApplyLabel(gallery);
        RewireFocus(container);
        HookLocaleOnce();
    }

    private static bool _localeHooked;

    private static void HookLocaleOnce()
    {
        if (_localeHooked)
            return;

        _localeHooked = true;
        LocString.SubscribeToLocaleChange(ApplyPauseLabelIfPresent);
    }

    internal static void ApplyPauseLabelIfPresent()
    {
        var stack = NRun.Instance?.GlobalUi?.SubmenuStack?.Stack;
        var button = stack?.FindChild(ButtonName, recursive: true, owned: false) as NPauseMenuButton;
        if (button != null && GodotObject.IsInstanceValid(button))
            ApplyLabel(button);
    }

    internal static void ApplyLabel(NPauseMenuButton button)
    {
        var text = StrAchievementLoc.Text("MENU.gallery");
        var label = button.GetNodeOrNull<MegaLabel>("Label");
        if (label != null)
        {
            label.SetTextAutoSize(text);
            return;
        }

        if (button.GetChildCount() > 0 && button.GetChild(0) is MegaLabel fallback)
            fallback.SetTextAutoSize(text);
    }

    private static void GrowPanelForExtraButton(NPauseMenu menu, NPauseMenuButton gallery)
    {
        var panel = menu.GetNodeOrNull<Control>("PanelContainer");
        if (panel == null || panel.HasMeta(GrownMeta))
            return;

        var extra = gallery.CustomMinimumSize.Y;
        if (extra <= 0f)
            extra = 80f;

        panel.OffsetTop -= extra * 0.5f;
        panel.OffsetBottom += extra * 0.5f;
        panel.SetMeta(GrownMeta, true);
    }

    private static void DuplicateLocalMaterial(NPauseMenuButton button)
    {
        var image = button.GetNodeOrNull<TextureRect>("ButtonImage");
        if (image?.Material is ShaderMaterial material)
            image.Material = (ShaderMaterial)material.Duplicate();
    }

    private static void DisconnectReleased(NPauseMenuButton button)
    {
        var signal = NClickableControl.SignalName.Released;
        foreach (var conn in button.GetSignalConnectionList(signal))
        {
            if (conn.TryGetValue("callable", out var callable))
            {
                var bound = callable.AsCallable();
                if (button.IsConnected(signal, bound))
                    button.Disconnect(signal, bound);
            }
        }
    }

    private static void RewireFocus(Control container)
    {
        var buttons = new List<NPauseMenuButton>();
        foreach (var child in container.GetChildren())
        {
            if (child is NPauseMenuButton button)
                buttons.Add(button);
        }

        for (var i = 0; i < buttons.Count; i++)
        {
            var button = buttons[i];
            button.FocusNeighborLeft = button.GetPath();
            button.FocusNeighborRight = button.GetPath();
            button.FocusNeighborTop = (i > 0 ? buttons[i - 1] : buttons[^1]).GetPath();
            button.FocusNeighborBottom = (i < buttons.Count - 1 ? buttons[i + 1] : buttons[0]).GetPath();
        }
    }
}

[HarmonyPatch(typeof(NPauseMenu), nameof(NPauseMenu.Initialize))]
internal static class StrAchievementPauseMenuInitializePatch
{
    [HarmonyPostfix]
    private static void Postfix(NPauseMenu __instance)
    {
        var gallery = __instance.GetNodeOrNull<NPauseMenuButton>(
            $"%ButtonContainer/{StrAchievementPauseMenuPatch.ButtonName}");
        if (gallery != null)
            StrAchievementPauseMenuPatch.ApplyLabel(gallery);
    }
}

[HarmonyPatch(typeof(NPauseMenu), nameof(NPauseMenu.OnSubmenuClosed))]
internal static class StrAchievementPauseMenuClosedPatch
{
    [HarmonyPrefix]
    private static void Prefix()
    {
        StrAchievementGallery.Close();
    }
}

[HarmonyPatch]
internal static class StrAchievementPauseMenuCloseToMenuPatch
{
    private static bool Prepare() => PauseMenuApi.CloseToMenu != null;
    private static MethodBase TargetMethod() => PauseMenuApi.CloseToMenu!;

    [HarmonyPrefix]
    private static void Prefix(NPauseMenu __instance)
    {
        StrAchievementGallery.Close();
        __instance.GetNodeOrNull<NPauseMenuButton>(
            $"%ButtonContainer/{StrAchievementPauseMenuPatch.ButtonName}")?.Disable();
    }
}
