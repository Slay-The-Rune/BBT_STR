using STS2RitsuLib;
using STS2RitsuLib.Data;
using STS2RitsuLib.RuntimeInput;
using STS2RitsuLib.Settings;
using STS2RitsuLib.Utils.Persistence;

namespace BBT_STR.Combat;

/// <summary>注册弹幕按键 / 透明度设置页。</summary>
internal static class DanmakuSettingsRegistration
{
    internal const string DataKey = "danmaku_settings";

    internal const string FileName = "danmaku_settings.json";

    internal static void RegisterData()
    {
        ModDataStore.For(MainFile.ModId).Register(
            DataKey,
            FileName,
            SaveScope.Global,
            () => new DanmakuSettingsDto(),
            autoCreateIfMissing: true);
    }

    internal static void RegisterUi()
    {
        static ModSettingsText Text(string key) => ModSettingsText.I18N(MainFile.Localization, "UI.settings." + key, key);

        RitsuLibFramework.RegisterModSettings(
            MainFile.ModId,
            page => page
                .WithTitle(ModSettingsText.Literal("Slay the Rune"))
                .WithModDisplayName(ModSettingsText.Literal("BBT_STR"))
                .AddSection(
                    "danmaku_controls",
                    section => section
                        .WithTitle(Text("controls"))
                        .AddCustom("touch_layout", Text("pad.edit"), DanmakuTouchEditor.CreateOpener)
                        .AddEnumChoice(
                            "touch_controls",
                            Text("touch"),
                            new ModSettingsValueBinding<DanmakuSettingsDto, TouchControlMode>(
                                MainFile.ModId, DataKey, SaveScope.Global,
                                s => s.TouchControls, (s, v) => s.TouchControls = v),
                            mode => Text("touch" + mode),
                            description: Text("touchDescription"))
                        .AddKeyBinding(
                            "move_up",
                            Text("moveUp"),
                            BindList(s => s.MoveUp, (s, v) => s.MoveUp = NormalizeList(v)),
                            allowMultipleBindings: true,
                            allowModifierCombos: false,
                            allowModifierOnly: false,
                            distinguishModifierSides: false,
                            description: Text("moveDescription"))
                        .AddKeyBinding(
                            "move_down",
                            Text("moveDown"),
                            BindList(s => s.MoveDown, (s, v) => s.MoveDown = NormalizeList(v)),
                            allowMultipleBindings: true,
                            allowModifierCombos: false,
                            allowModifierOnly: false,
                            distinguishModifierSides: false,
                            description: Text("moveDescription"))
                        .AddKeyBinding(
                            "move_left",
                            Text("moveLeft"),
                            BindList(s => s.MoveLeft, (s, v) => s.MoveLeft = NormalizeList(v)),
                            allowMultipleBindings: true,
                            allowModifierCombos: false,
                            allowModifierOnly: false,
                            distinguishModifierSides: false,
                            description: Text("moveDescription"))
                        .AddKeyBinding(
                            "move_right",
                            Text("moveRight"),
                            BindList(s => s.MoveRight, (s, v) => s.MoveRight = NormalizeList(v)),
                            allowMultipleBindings: true,
                            allowModifierCombos: false,
                            allowModifierOnly: false,
                            distinguishModifierSides: false,
                            description: Text("moveDescription"))
                        .AddKeyBinding(
                            "jump",
                            Text("jump"),
                            BindList(s => s.Jump, (s, v) => s.Jump = NormalizeList(v)),
                            allowMultipleBindings: true,
                            allowModifierCombos: false,
                            allowModifierOnly: false,
                            distinguishModifierSides: false,
                            description: Text("jumpDescription"))
                        .AddKeyBinding(
                            "dash",
                            Text("dash"),
                            BindList(s => s.Dash, (s, v) => s.Dash = NormalizeList(v)),
                            allowMultipleBindings: true,
                            allowModifierCombos: false,
                            allowModifierOnly: true,
                            distinguishModifierSides: false,
                            description: Text("dashDescription"))
                        .AddKeyBinding(
                            "grab",
                            Text("grab"),
                            BindList(s => s.Grab, (s, v) => s.Grab = NormalizeList(v)),
                            allowMultipleBindings: true,
                            allowModifierCombos: false,
                            allowModifierOnly: false,
                            distinguishModifierSides: false,
                            description: Text("grabDescription"))
                        .AddKeyBinding(
                            "shoot",
                            Text("shoot"),
                            BindList(s => s.Shoot, (s, v) => s.Shoot = NormalizeList(v)),
                            allowMultipleBindings: true,
                            allowModifierCombos: false,
                            allowModifierOnly: false,
                            distinguishModifierSides: false,
                            description: Text("shootDescription"))
                        .AddKeyBinding(
                            "time_stop",
                            Text("timeStop"),
                            BindList(s => s.TimeStop, (s, v) => s.TimeStop = NormalizeList(v)),
                            allowMultipleBindings: true,
                            allowModifierCombos: false,
                            allowModifierOnly: false,
                            distinguishModifierSides: false,
                            description: Text("timeStopDescription")))
                .AddSection(
                    "danmaku_display",
                    section => section
                        .WithTitle(Text("display"))
                        .AddIntSlider(
                            "mp_soul_opacity",
                            Text("soulOpacity"),
                            new ModSettingsValueBinding<DanmakuSettingsDto, int>(
                                MainFile.ModId,
                                DataKey,
                                SaveScope.Global,
                                s => s.MultiplayerSoulOpacity,
                                (s, v) => s.MultiplayerSoulOpacity = Math.Clamp(v, 0, 10)),
                            minValue: 0,
                            maxValue: 10,
                            step: 1,
                            valueFormatter: v => $"{v}/10",
                            description: Text("soulOpacityDescription"))));
    }

    private static ModSettingsValueBinding<DanmakuSettingsDto, List<string>> BindList(
        Func<DanmakuSettingsDto, List<string>> get,
        Action<DanmakuSettingsDto, List<string>> set) =>
        new(MainFile.ModId, DataKey, SaveScope.Global, get, set);

    private static List<string> NormalizeList(List<string>? list)
    {
        if (list == null || list.Count == 0)
            return [];

        var result = new List<string>(list.Count);
        foreach (var raw in list)
        {
            if (string.IsNullOrWhiteSpace(raw))
                continue;

            var normalized = RuntimeHotkeyService.NormalizeOrDefault(raw.Trim(), raw.Trim());
            if (result.Exists(x => string.Equals(x, normalized, StringComparison.OrdinalIgnoreCase)))
                continue;

            result.Add(normalized);
        }

        return result;
    }
}
