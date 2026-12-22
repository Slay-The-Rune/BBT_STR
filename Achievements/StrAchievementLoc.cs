using MegaCrit.Sts2.Core.Localization;

namespace BBT_STR.Achievements;

internal static class StrAchievementLoc
{
    internal static bool IsZhs =>
        string.Equals(LocManager.Instance?.Language, "zhs", StringComparison.OrdinalIgnoreCase);

    internal static string Text(string key) => StrLocalization.Get("str_achievements", key, key);

    internal static string Format(string key, params (string Name, string Value)[] vars)
    {
        var text = Text(key);
        foreach (var (name, value) in vars)
            text = text.Replace("{" + name + "}", value, StringComparison.Ordinal);

        return text;
    }

    internal static string Title(StrAchievementDef def, bool unlocked)
    {
        if (!unlocked && def.Hidden)
            return Text("LOCKED.title");

        return Text(def.LocKey + ".title");
    }

    internal static string Description(StrAchievementDef def, bool unlocked)
    {
        if (!unlocked && def.Hidden)
            return Text("LOCKED.secretDescription");

        return Text(def.LocKey + ".description");
    }
}
