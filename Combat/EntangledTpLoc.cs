using System.Reflection;
using System.Text.Json;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat;

/// <summary>
/// 缠身额外 TP 的文案。游戏从 pck 的
/// <c>res://BBT_STR/localization/&lt;语言&gt;/afflictions.json</c> 合并进表 <c>afflictions</c>。
/// 虚拟 I18N 表只认 <c>BBT_STR/localization.&lt;语言&gt;.json</c>，读不到按表拆开的文件。
/// </summary>
internal static class EntangledTpLoc
{
    internal const string AfflictionTable = "afflictions";

    internal const string DescriptionKey = "BBT_STR_ENTANGLED_TP.description";

    internal const string ExtraCardTextKey = "BBT_STR_ENTANGLED_TP.extraCardText";

    internal const string PowerDescriptionKey = "BBT_STR_ENTANGLED_TP.powerDescription";

    internal const string CardBadgeKey = "BBT_STR_ENTANGLED_TP.cardBadge";

    internal const string CardBadgeCaptionKey = "BBT_STR_ENTANGLED_TP.cardBadgeCaption";

    internal const string PreviewKey = "BBT_STR_ENTANGLED_TP.preview";

    private const string EmbeddedStem = "BBT_STR/localization/afflictions";

    private static bool _localeHooked;

    internal static void Register()
    {
        TryMergeIntoAfflictions();
        if (_localeHooked)
            return;

        try
        {
            LocString.SubscribeToLocaleChange(TryMergeIntoAfflictions);
            _localeHooked = true;
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"BBT_STR entangled loc: locale hook skipped ({ex.Message})");
        }
    }

    internal static LocString Description(AbstractModel model, string vanilla) =>
        Compose(DescriptionKey, model, vanilla, tpPercent: 0);

    internal static LocString ExtraCardText(AbstractModel model, string vanilla, int tpPercent) =>
        Compose(ExtraCardTextKey, model, vanilla, tpPercent);

    internal static LocString PowerDescription(AbstractModel model, string vanilla) =>
        Compose(PowerDescriptionKey, model, vanilla, tpPercent: 0);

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

    private static void TryMergeIntoAfflictions()
    {
        try
        {
            var table = LocManager.Instance?.GetTable(AfflictionTable);
            var entries = LoadEmbedded(CurrentLanguage());
            if (table == null || entries == null || entries.Count == 0)
                return;

            table.MergeWith(entries);
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"BBT_STR entangled loc: merge skipped ({ex.Message})");
        }
    }

    private static Dictionary<string, string>? LoadEmbedded(string language)
    {
        var name = $"{EmbeddedStem}.{language}.json";
        var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (stream == null && language != "eng")
        {
            name = $"{EmbeddedStem}.eng.json";
            stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        }

        if (stream == null)
            return null;

        using (stream)
            return JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
    }

    private static string CurrentLanguage() =>
        Achievements.StrAchievementLoc.IsZhs ? "zhs" : "eng";

    private static LocString Compose(string key, AbstractModel model, string vanilla, int tpPercent)
    {
        var loc = new LocString(AfflictionTable, key);
        var prefix = vanilla ?? "";
        if (key == ExtraCardTextKey && prefix.Length > 0)
            prefix = prefix.TrimEnd() + "\n";

        loc.Add("Vanilla", prefix);
        loc.Add("PercentPerEnergy", (int)EntangledTpCost.PercentPerEnergy);
        loc.Add("TpPercent", tpPercent);
        loc.Add("Amount", tpPercent);
        loc.Add("energyPrefix", EnergyPrefix(model));
        return loc;
    }

    private static string EnergyPrefix(AbstractModel model)
    {
        try
        {
            if (model is AfflictionModel affliction && affliction.Card != null)
                return EnergyIconHelper.GetPrefix(affliction.Card);

            return EnergyIconHelper.GetPrefix(model);
        }
        catch
        {
            return "";
        }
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
        try
        {
            var raw = new LocString(AfflictionTable, key).GetRawText();
            if (IsUsable(key, raw))
                return raw;
        }
        catch
        {
            // 表还没合并时用兜底。
        }

        return Fallback(key);
    }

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
                ? $"打出时，每点能量额外消耗{perEnergy}%TP。攻击牌额外消耗1点能量。"
                : $"Playing it costs an extra {perEnergy}% TP per Energy. Attacks cost 1 more Energy.",
            ExtraCardTextKey => zhs ? "{TpPercent}%TP" : "{TpPercent}% TP",
            PowerDescriptionKey => zhs
                ? $"被缠身的攻击牌打出时，每点能量额外消耗{perEnergy}%TP。攻击牌额外消耗1点能量。"
                : $"Playing an Entangled Attack costs an extra {perEnergy}% TP per Energy. Attacks cost 1 more Energy.",
            CardBadgeKey => "{Amount}%",
            CardBadgeCaptionKey => "TP",
            PreviewKey => "-{Amount}%",
            _ => key,
        };
    }
}
