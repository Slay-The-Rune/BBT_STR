using BBT_STR.Achievements;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;

namespace BBT_STR.Patches;

[HarmonyPatch(typeof(NMainMenu), nameof(NMainMenu._Ready))]
internal static class StrAchievementMainMenuPatch
{
    private const string ButtonName = "BBT_STR_GalleryButton";

    [HarmonyPostfix]
    private static void Postfix(NMainMenu __instance)
    {
        StrAchievementLoc.EnsureLocaleHooked();
        StrAchievementRuntime.Ensure();

        var buttons = __instance.GetNodeOrNull<Control>("MainMenuTextButtons");
        var settings = buttons?.GetNodeOrNull<NMainMenuTextButton>("SettingsButton");
        if (buttons == null || settings == null)
            return;

        if (buttons.GetNodeOrNull<NMainMenuTextButton>(ButtonName) != null)
            return;

        var gallery = settings.Duplicate() as NMainMenuTextButton;
        if (gallery == null)
            return;

        gallery.Name = ButtonName;
        buttons.AddChild(gallery);
        buttons.MoveChild(gallery, settings.GetIndex());

        DisconnectReleased(gallery);
        gallery.Connect(
            NClickableControl.SignalName.Released,
            Callable.From<NButton>(_ => StrAchievementGallery.Open(__instance)));

        ApplyLabel(gallery);
        HookLocaleOnce();
    }

    private static bool _localeHooked;

    private static void HookLocaleOnce()
    {
        if (_localeHooked)
            return;

        _localeHooked = true;
        LocString.SubscribeToLocaleChange(() =>
        {
            var menu = MegaCrit.Sts2.Core.Nodes.NGame.Instance?.MainMenu;
            var button = menu?.GetNodeOrNull<NMainMenuTextButton>($"MainMenuTextButtons/{ButtonName}");
            if (button != null && GodotObject.IsInstanceValid(button))
                ApplyLabel(button);
        });
    }

    private static void ApplyLabel(NMainMenuTextButton button)
    {
        AccessTools.Field(typeof(NMainMenuTextButton), "_locString")?.SetValue(button, null);
        if (button.label != null)
        {
            button.label.Text = StrAchievementLoc.Text("MENU.gallery");
            return;
        }

        if (button.GetChildCount() > 0 && button.GetChild(0) is MegaCrit.Sts2.addons.mega_text.MegaLabel label)
            label.Text = StrAchievementLoc.Text("MENU.gallery");
    }

    private static void DisconnectReleased(NMainMenuTextButton button)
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
}
