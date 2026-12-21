using BBT_STR.Persistence;

namespace BBT_STR.Combat;

internal static class DanmakuSettingsRegistration
{
    internal static void Register() => DanmakuInput.UseSettings(StrData.Controls.Value);

    internal static DanmakuSettingsDto Draft() => StrData.Controls.Copy();

    internal static List<TouchScheme> ReadLayouts() => StrData.Controls.Value.TouchLayouts;

    internal static void SaveLayouts(List<TouchScheme> layouts)
    {
        var next = Draft();
        next.TouchLayouts = layouts;
        Save(next);
    }

    internal static void SaveControls(DanmakuSettingsDto draft)
    {
        // The layout editor has its own Save and Cancel actions.
        draft.TouchLayouts = ReadLayouts();
        Save(draft);
    }

    private static void Save(DanmakuSettingsDto draft)
    {
        StrData.Controls.Save(draft);
        Register();
    }
}
