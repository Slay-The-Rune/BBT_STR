using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat;

internal static class EntangledTpLoc
{
    internal const string AfflictionTable = "afflictions";

    internal const string DescriptionKey = "BBT_STR_ENTANGLED_TP.description";

    internal const string PowerDescriptionKey = "BBT_STR_ENTANGLED_TP.powerDescription";

    internal const string CardBadgeKey = "BBT_STR_ENTANGLED_TP.cardBadge";

    internal const string CardBadgeCaptionKey = "BBT_STR_ENTANGLED_TP.cardBadgeCaption";

    internal const string PreviewKey = "BBT_STR_ENTANGLED_TP.preview";

    internal static LocString Description(AbstractModel model) =>
        Compose(DescriptionKey, model, tpPercent: 0);

    internal static LocString PowerDescription(PowerModel model) =>
        Compose(PowerDescriptionKey, model, tpPercent: 0, turns: model.Amount);

    internal static string Preview(int percent) =>
        Format(PreviewKey, ("Amount", percent.ToString()));

    private static LocString Compose(string key, AbstractModel model, int tpPercent, decimal? turns = null)
    {
        var loc = new LocString(AfflictionTable, key);
        loc.Add("PercentPerEnergy", (int)EntangledTpCost.PercentPerEnergy);
        loc.Add("TpPercent", tpPercent);
        if (turns != null)
            loc.Add("Amount", turns.Value);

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
                ? $"费用增加1点能量。打出时按此牌的最终能量费用，每点能量额外消耗{perEnergy}%TP。"
                : $"Costs 1 more Energy. Playing it also costs {perEnergy}% TP per Energy of its final Energy cost.",
            PowerDescriptionKey => zhs
                ? $"持续数回合，攻击牌的费用增加1点能量。被缠身的攻击牌打出时，按其最终能量费用，每点能量额外消耗{perEnergy}%TP。"
                : $"For several turns, Attacks cost 1 more Energy. An Entangled Attack also costs {perEnergy}% TP per Energy of its final Energy cost.",
            CardBadgeKey => "{Amount}%",
            CardBadgeCaptionKey => "TP",
            PreviewKey => "-{Amount}%",
            _ => key,
        };
    }
}
