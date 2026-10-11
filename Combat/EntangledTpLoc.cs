using MegaCrit.Sts2.Core.Localization;
using STS2RitsuLib;

namespace BBT_STR.Combat;

/// <summary>缠身额外 TP 消耗的文案。只走本模组已有的 zhs / eng 表。</summary>
internal static class EntangledTpLoc
{
    internal const string DescriptionKey = "BBT_STR_ENTANGLED_TP.description";

    internal const string ExtraCardTextKey = "BBT_STR_ENTANGLED_TP.extraCardText";

    internal const string PowerDescriptionKey = "BBT_STR_ENTANGLED_TP.powerDescription";

    internal const string CardBadgeKey = "BBT_STR_ENTANGLED_TP.cardBadge";

    internal const string CardBadgeCaptionKey = "BBT_STR_ENTANGLED_TP.cardBadgeCaption";

    internal const string PreviewKey = "BBT_STR_ENTANGLED_TP.preview";

    internal static LocString Description(string vanilla) =>
        Compose(DescriptionKey, vanilla, tpPercent: 0);

    internal static LocString ExtraCardText(string vanilla, int tpPercent) =>
        Compose(ExtraCardTextKey, vanilla, tpPercent);

    internal static LocString PowerDescription(string vanilla) =>
        Compose(PowerDescriptionKey, vanilla, tpPercent: 0);

    internal static string BadgeAmount(int percent) =>
        Format(CardBadgeKey, ("Amount", percent.ToString()));

    internal static string BadgeCaption() => Format(CardBadgeCaptionKey);

    internal static string Preview(int percent) =>
        Format(PreviewKey, ("Amount", percent.ToString()));

    internal static string SafeFormatted(LocString? loc)
    {
        if (loc == null)
            return "";

        try
        {
            var formatted = loc.GetFormattedText();
            if (!string.IsNullOrWhiteSpace(formatted))
                return formatted;
        }
        catch
        {
            // 原版占位符还没填完时退回原文。
        }

        try
        {
            return loc.GetRawText() ?? "";
        }
        catch
        {
            return "";
        }
    }

    private static LocString Compose(string key, string vanilla, int tpPercent)
    {
        var loc = new LocString(TableId(), key);
        var prefix = vanilla ?? "";
        if (key == ExtraCardTextKey && prefix.Length > 0)
            prefix = prefix.TrimEnd() + "\n";

        loc.Add("Vanilla", prefix);
        loc.Add("PercentPerEnergy", (int)EntangledTpCost.PercentPerEnergy);
        loc.Add("TpPercent", tpPercent);
        loc.Add("Amount", tpPercent);
        return loc;
    }

    private static string Format(string key, params (string Name, string Value)[] vars)
    {
        var text = Resolve(key);
        foreach (var (name, value) in vars)
            text = text.Replace("{" + name + "}", value, StringComparison.Ordinal);

        return text;
    }

    private static string Resolve(string key)
    {
        var i18N = Achievements.StrAchievementLoc.Source;
        if (i18N != null && i18N.TryGet(key, out var value) && IsUsable(key, value))
            return value;

        try
        {
            var raw = new LocString(TableId(), key).GetRawText();
            if (IsUsable(key, raw))
                return raw;
        }
        catch
        {
            // 本地化表还没挂上时用下面的兜底。
        }

        return Fallback(key);
    }

    private static string TableId() =>
        RitsuLibFramework.GetI18NLocTableId(MainFile.ModId, "afflictions");

    private static bool IsUsable(string key, string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && !string.Equals(value, key, StringComparison.Ordinal);

    private static string Fallback(string key)
    {
        var perEnergy = ((int)EntangledTpCost.PercentPerEnergy).ToString();
        var zhs = Achievements.StrAchievementLoc.IsZhs;
        return key switch
        {
            DescriptionKey => zhs
                ? $"打出时，每点能量额外消耗{perEnergy}%TP（不含缠结增加的能量；X费按当前能量）。TP不足则无法打出。"
                : $"Playing it also costs {perEnergy}% TP per Energy (Entangled's added Energy is not counted; X uses your current Energy). It cannot be played without enough TP.",
            ExtraCardTextKey => zhs ? "{TpPercent}%TP" : "{TpPercent}% TP",
            PowerDescriptionKey => zhs
                ? $"被缠身的攻击牌打出时，每点能量额外消耗{perEnergy}%TP（不含缠结增加的能量）。TP不足则无法打出。"
                : $"Playing an Entangled Attack also costs {perEnergy}% TP per Energy (Entangled's added Energy is not counted). It cannot be played without enough TP.",
            CardBadgeKey => "{Amount}%",
            CardBadgeCaptionKey => "TP",
            PreviewKey => "-{Amount}%",
            _ => key,
        };
    }
}
