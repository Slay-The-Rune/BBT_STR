using STS2RitsuLib;
using STS2RitsuLib.Data;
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

    // The existing settings page mutates this DTO in place. Rebind on combat setup
    // after a profile reload, never read the backing store from the frame loop.
    private static void RefreshInput()
    {
        try
        {
            DanmakuInput.UseSettings(ModDataStore.For(MainFile.ModId).Get<DanmakuSettingsDto>(DataKey));
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"Could not load controls, using defaults: {ex.Message}");
            DanmakuInput.UseSettings(new DanmakuSettingsDto());
        }
    }

    internal static void RegisterUi()
    {
        RefreshInput();
        MegaCrit.Sts2.Core.Combat.CombatManager.Instance!.CombatSetUp += _ => RefreshInput();
        static ModSettingsText Text(string key) => ModSettingsText.Dynamic(() => StrLocalization.Ui("UI.settings." + key, key));

        RitsuLibFramework.RegisterModSettings(
            MainFile.ModId,
            page => page
                .WithTitle(ModSettingsText.Literal("Slay the Rune"))
                .WithModDisplayName(ModSettingsText.Literal("BBT_STR"))
                .AddSection(
                    "danmaku_controls",
                    section => section
                        .WithTitle(Text("controls"))
                        .AddCustom("touch_layout", Text("pad.edit"), _ => DanmakuTouchEditor.CreateOpener())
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

    private static readonly ModSettingsValueBinding<DanmakuSettingsDto, List<TouchScheme>> Layouts =
        new(MainFile.ModId, DataKey, SaveScope.Global, s => s.TouchLayouts, (s, layouts) => s.TouchLayouts = layouts);

    internal static List<TouchScheme> ReadLayouts() => Layouts.Read();

    internal static void SaveLayouts(List<TouchScheme> draft)
    {
        var previous = Layouts.Read();
        try
        {
            Layouts.Write(draft);
            Layouts.Save();
        }
        catch
        {
            Layouts.Write(previous);
            throw;
        }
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

            var normalized = DanmakuBinding.Normalize(raw);
            if (result.Exists(x => string.Equals(x, normalized, StringComparison.OrdinalIgnoreCase)))
                continue;

            result.Add(normalized);
        }

        return result;
    }
}
