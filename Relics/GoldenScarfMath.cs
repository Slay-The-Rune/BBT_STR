using System.Globalization;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;

namespace BBT_STR.Relics;

/// <summary>
/// 金色围巾的数值和能量费用分布。数值在截断前的平均变化约为 +2.29。
/// </summary>
internal static class GoldenScarfMath
{
    internal const int MaxMagnitude = 30;
    internal const double PositiveChance = 0.67;
    internal const decimal ValueCeiling = 999999999m;
    private const double EnergyCostDecreaseChance = 2d / 3d;

    private static readonly double[] MagnitudeWeights = BuildMagnitudeWeights();
    private static readonly double MagnitudeWeightSum = MagnitudeWeights.Sum();

    internal static string BuildPayload(CardModel card, Rng rng)
    {
        var canonical = card.CanonicalInstance;
        var parts = new List<string>();
        foreach (var pair in card.DynamicVars)
        {
            if (!ShouldRandomize(pair.Value))
                continue;

            var current = pair.Value.BaseValue;
            var canonicalValue = CanonicalValue(canonical, pair.Key, current);
            var rolled = Clamp(current + SampleDelta(() => rng.NextDouble(), current, 0m, ValueCeiling), 0m, ValueCeiling);
            var stored = canonicalValue + (rolled - current);
            parts.Add(Uri.EscapeDataString(pair.Key) + "=" + stored.ToString(CultureInfo.InvariantCulture));
        }

        if (card.EnergyCost.CostsX)
            return string.Join(';', parts);

        var currentCost = card.EnergyCost.GetWithModifiers(CostModifiers.None);
        var canonicalCost = card.EnergyCost.Canonical;
        var rolledCost = SampleEnergyCost(() => rng.NextDouble(), currentCost);
        var storedCost = canonicalCost + (rolledCost - currentCost);
        var costSuffix = "|c=" + storedCost.ToString(CultureInfo.InvariantCulture);
        return string.Join(';', parts) + costSuffix;
    }

    internal static bool TryRead(string? payload, out List<(string Name, decimal Value)> values, out int? energyCost)
    {
        values = [];
        energyCost = null;
        if (string.IsNullOrEmpty(payload))
            return false;

        var pipe = payload.Split('|');
        if (pipe[0].Length > 0)
        {
            foreach (var entry in pipe[0].Split(';'))
            {
                var separator = entry.IndexOf('=');
                if (separator <= 0)
                    continue;
                var name = Uri.UnescapeDataString(entry[..separator]);
                if (!decimal.TryParse(entry[(separator + 1)..], NumberStyles.Number, CultureInfo.InvariantCulture, out var number))
                    continue;
                values.Add((name, number));
            }
        }

        if (pipe.Length > 1
            && pipe[1].StartsWith("c=", StringComparison.Ordinal)
            && int.TryParse(pipe[1].AsSpan(2), NumberStyles.Integer, CultureInfo.InvariantCulture, out var cost))
            energyCost = cost;

        return values.Count > 0 || energyCost.HasValue;
    }

    internal static int SampleDelta(Func<double> nextDouble, decimal current, decimal minimum, decimal maximum)
    {
        var magnitude = SampleMagnitude(nextDouble);
        var atMinimum = current <= minimum;
        var atMaximum = current >= maximum;
        if (atMinimum && atMaximum)
            return 0;
        if (atMinimum)
            return magnitude;
        if (atMaximum)
            return -magnitude;

        return nextDouble() < PositiveChance ? magnitude : -magnitude;
    }

    internal static int SampleMagnitude(Func<double> nextDouble)
    {
        var roll = nextDouble() * MagnitudeWeightSum;
        double accumulated = 0;
        for (var i = 0; i < MagnitudeWeights.Length; i++)
        {
            accumulated += MagnitudeWeights[i];
            if (roll < accumulated)
                return i + 1;
        }

        return MaxMagnitude;
    }

    internal static int SampleEnergyCost(Func<double> nextDouble, int current)
    {
        if (current < 0)
            return current;

        var minimumCost = 0;
        var maximumCost = current == 0 ? 1 : current - 1;
        var roll = nextDouble();
        if (current is >= 1 and <= 3)
        {
            // 将抽中方向的区间映射回 [0, 1)，沿用同一次抽取决定费用。
            if (roll < EnergyCostDecreaseChance)
            {
                roll /= EnergyCostDecreaseChance;
            }
            else
            {
                minimumCost = current + 1;
                maximumCost = 4;
                roll = (roll - EnergyCostDecreaseChance) / (1d - EnergyCostDecreaseChance);
            }
        }

        double total = 0;
        var weights = new double[maximumCost - minimumCost + 1];
        for (var i = 0; i < weights.Length; i++)
        {
            var candidate = minimumCost + i;
            weights[i] = Math.Pow(2d, -Math.Abs(candidate - current));
            total += weights[i];
        }

        roll *= total;
        double accumulated = 0;
        for (var i = 0; i < weights.Length; i++)
        {
            accumulated += weights[i];
            if (roll < accumulated)
                return minimumCost + i;
        }

        return maximumCost;
    }

    private static bool ShouldRandomize(DynamicVar variable) =>
        variable is not CalculatedVar and not BoolVar and not StringVar and not IfUpgradedVar;

    private static decimal CanonicalValue(CardModel canonical, string name, decimal fallback)
    {
        foreach (var pair in canonical.DynamicVars)
        {
            if (pair.Key == name)
                return pair.Value.BaseValue;
        }

        return fallback;
    }

    private static decimal Clamp(decimal value, decimal minimum, decimal maximum) =>
        Math.Min(Math.Max(value, minimum), maximum);

    private static double[] BuildMagnitudeWeights()
    {
        var weights = new double[MaxMagnitude];
        for (var magnitude = 1; magnitude <= MaxMagnitude; magnitude++)
            weights[magnitude - 1] = 1d / Math.Pow(magnitude, 1.1d);
        return weights;
    }
}
