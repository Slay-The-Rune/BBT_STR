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
        RitsuLibFramework.RegisterModSettings(
            MainFile.ModId,
            page => page
                .WithTitle(ModSettingsText.Literal("Slay the Rune"))
                .WithModDisplayName(ModSettingsText.Literal("BBT_STR"))
                .AddSection(
                    "danmaku_controls",
                    section => section
                        .WithTitle(ModSettingsText.Literal("弹幕控制"))
                        .AddKeyBinding(
                            "move_up",
                            ModSettingsText.Literal("上移"),
                            BindList(s => s.MoveUp, (s, v) => s.MoveUp = NormalizeList(v)),
                            allowMultipleBindings: true,
                            allowModifierCombos: false,
                            allowModifierOnly: false,
                            distinguishModifierSides: false,
                            description: ModSettingsText.Literal("所有灵魂共用，可多绑"))
                        .AddKeyBinding(
                            "move_down",
                            ModSettingsText.Literal("下移"),
                            BindList(s => s.MoveDown, (s, v) => s.MoveDown = NormalizeList(v)),
                            allowMultipleBindings: true,
                            allowModifierCombos: false,
                            allowModifierOnly: false,
                            distinguishModifierSides: false,
                            description: ModSettingsText.Literal("所有灵魂共用，可多绑"))
                        .AddKeyBinding(
                            "move_left",
                            ModSettingsText.Literal("左移"),
                            BindList(s => s.MoveLeft, (s, v) => s.MoveLeft = NormalizeList(v)),
                            allowMultipleBindings: true,
                            allowModifierCombos: false,
                            allowModifierOnly: false,
                            distinguishModifierSides: false,
                            description: ModSettingsText.Literal("所有灵魂共用，可多绑"))
                        .AddKeyBinding(
                            "move_right",
                            ModSettingsText.Literal("右移"),
                            BindList(s => s.MoveRight, (s, v) => s.MoveRight = NormalizeList(v)),
                            allowMultipleBindings: true,
                            allowModifierCombos: false,
                            allowModifierOnly: false,
                            distinguishModifierSides: false,
                            description: ModSettingsText.Literal("所有灵魂共用，可多绑"))
                        .AddKeyBinding(
                            "jump",
                            ModSettingsText.Literal("跳跃（蓝魂）"),
                            BindList(s => s.Jump, (s, v) => s.Jump = NormalizeList(v)),
                            allowMultipleBindings: true,
                            allowModifierCombos: false,
                            allowModifierOnly: false,
                            distinguishModifierSides: false,
                            description: ModSettingsText.Literal("默认含 Z / Space；可多绑"))
                        .AddKeyBinding(
                            "dash",
                            ModSettingsText.Literal("冲刺（蓝魂）"),
                            BindList(s => s.Dash, (s, v) => s.Dash = NormalizeList(v)),
                            allowMultipleBindings: true,
                            allowModifierCombos: false,
                            allowModifierOnly: true,
                            distinguishModifierSides: false,
                            description: ModSettingsText.Literal("允许单独绑定 Shift"))
                        .AddKeyBinding(
                            "grab",
                            ModSettingsText.Literal("抓墙（蓝魂）"),
                            BindList(s => s.Grab, (s, v) => s.Grab = NormalizeList(v)),
                            allowMultipleBindings: true,
                            allowModifierCombos: false,
                            allowModifierOnly: false,
                            distinguishModifierSides: false,
                            description: ModSettingsText.Literal("按住贴墙攀爬；默认 X / V"))
                        .AddKeyBinding(
                            "shoot",
                            ModSettingsText.Literal("射击（黄魂）"),
                            BindList(s => s.Shoot, (s, v) => s.Shoot = NormalizeList(v)),
                            allowMultipleBindings: true,
                            allowModifierCombos: false,
                            allowModifierOnly: false,
                            distinguishModifierSides: false,
                            description: ModSettingsText.Literal("默认含 Z；可多绑"))
                        .AddKeyBinding(
                            "time_stop",
                            ModSettingsText.Literal("时停（青魂）"),
                            BindList(s => s.TimeStop, (s, v) => s.TimeStop = NormalizeList(v)),
                            allowMultipleBindings: true,
                            allowModifierCombos: false,
                            allowModifierOnly: false,
                            distinguishModifierSides: false,
                            description: ModSettingsText.Literal("默认 Z；发动后冻弹/敌/UI 1.8 秒")))
                .AddSection(
                    "danmaku_display",
                    section => section
                        .WithTitle(ModSettingsText.Literal("弹幕显示"))
                        .AddIntSlider(
                            "mp_soul_opacity",
                            ModSettingsText.Literal("联机其他灵魂透明度"),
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
                            description: ModSettingsText.Literal("0=全透明，10=不透明；H 键仍可完全隐藏"))));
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
