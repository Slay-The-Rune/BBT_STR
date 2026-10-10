using BBT_STR.Combat;

namespace BBT_STR.Achievements;

internal static class StrAchievementCatalog
{
    internal static readonly StrAchievementDef[] All =
    [
        new(StrAchievementId.FaintCourage, "FAINT_COURAGE", Hidden: false),
        new(StrAchievementId.DarknessFalls, "DARKNESS_FALLS", Hidden: false),
        new(StrAchievementId.RudeBuster, "RUDE_BUSTER", Hidden: false),
        new(StrAchievementId.Cough, "COUGH", Hidden: false),
        new(StrAchievementId.WithYourPowersCombined, "WITH_YOUR_POWERS_COMBINED", Hidden: false, ProgressTarget: SoulColorCount),
        new(StrAchievementId.Undying, "UNDYING", Hidden: false),
        new(StrAchievementId.VioleNtTactics, "VIOLENT_TACTICS", Hidden: false),
        new(StrAchievementId.ButItRefused, "BUT_IT_REFUSED", Hidden: false),
        new(StrAchievementId.HyperDeath, "HYPERDEATH", Hidden: false),
        new(StrAchievementId.UltraDeath, "ULTRADEATH", Hidden: false),
        new(StrAchievementId.WoW, "WOW", Hidden: false),
        new(StrAchievementId.ThanksForPlaying, "THANKS_FOR_PLAYING", Hidden: true),
        new(StrAchievementId.DontForget, "DONT_FORGET", Hidden: true),
        new(StrAchievementId.UntilNextTime, "UNTIL_NEXT_TIME", Hidden: false),
        new(StrAchievementId.ATrueTactician, "A_TRUE_TACTICIAN", Hidden: false, ProgressTarget: TacticianTargetMs),
        new(StrAchievementId.TensionMax, "TENSION_MAX", Hidden: false, ProgressTarget: 100),
    ];

    private static readonly Dictionary<string, StrAchievementId> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["with_your_power_combined"] = StrAchievementId.WithYourPowersCombined,
        ["WithYourPowerCombined"] = StrAchievementId.WithYourPowersCombined,
        ["undyning"] = StrAchievementId.Undying,
        ["darkness_fall"] = StrAchievementId.DarknessFalls,
    };

    internal const int TacticianTargetMs = 2500;

    internal static int SoulColorCount => Enum.GetValues<DanmakuSoulColor>().Length;

    internal static bool TryGet(StrAchievementId id, out StrAchievementDef def)
    {
        foreach (var item in All)
        {
            if (item.Id == id)
            {
                def = item;
                return true;
            }
        }

        def = default;
        return false;
    }

    internal static bool TryParse(string token, out StrAchievementId id)
    {
        id = default;
        if (string.IsNullOrWhiteSpace(token))
            return false;

        token = token.Trim().Replace(' ', '_');
        if (Aliases.TryGetValue(token, out id))
            return true;

        foreach (var def in All)
        {
            if (string.Equals(token, def.InternalName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(token, def.LocKey, StringComparison.OrdinalIgnoreCase)
                || string.Equals(token, def.Id.ToString(), StringComparison.OrdinalIgnoreCase)
                || string.Equals(token, Snake(def.Id), StringComparison.OrdinalIgnoreCase))
            {
                id = def.Id;
                return true;
            }
        }

        return false;
    }

    internal static string Snake(StrAchievementId id)
    {
        var raw = id.ToString();
        var chars = new List<char>(raw.Length + 4);
        for (var i = 0; i < raw.Length; i++)
        {
            var c = raw[i];
            if (i > 0 && char.IsUpper(c) && (char.IsLower(raw[i - 1]) || (i + 1 < raw.Length && char.IsLower(raw[i + 1]))))
                chars.Add('_');
            chars.Add(char.ToLowerInvariant(c));
        }

        return new string(chars.ToArray());
    }
}
