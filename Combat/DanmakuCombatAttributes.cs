using System.Globalization;
using BBT_STR.Relics;
using MegaCrit.Sts2.Core.Entities.Players;

namespace BBT_STR.Combat;

/// <summary>
/// 弹幕战斗属性。无敌时间先加秒数，再乘百分比；伤害加成按玩家持有的遗物合计。
/// </summary>
internal static class DanmakuCombatAttributes
{
    internal const decimal DefaultInvulnerabilitySeconds = 1.3m;

    internal static decimal InvulnerabilitySeconds(Player? player, float activeHitDuration)
    {
        var basis = activeHitDuration == DanmakuInvulnerability.DurationSeconds
            ? DefaultInvulnerabilitySeconds
            : (decimal)activeHitDuration;
        decimal flat = 0m;
        decimal percent = 0m;
        if (player != null)
        {
            foreach (var relic in player.Relics)
            {
                switch (relic)
                {
                    case PendantBox:
                        flat += PendantBox.FlatSeconds;
                        break;
                    case ConcaveLens:
                        percent += ConcaveLens.Percent;
                        break;
                }
            }
        }

        return (basis + flat) * (1m + percent);
    }

    internal static decimal DamageReduction(Player? player) => 0m;

    internal static decimal NormalAttackBonus(Player? player) => 0m;

    internal static decimal EliteAttackBonus(Player? player) => Count<BlackShard>(player) * BlackShard.DamageBonus;

    internal static decimal BossAttackBonus(Player? player) => Count<BlackShard>(player) * BlackShard.DamageBonus;

    internal static string Format(Player? player, float activeHitDuration, string id)
    {
        if (string.Equals(id, "all", StringComparison.OrdinalIgnoreCase))
        {
            var lines = new[]
            {
                Line("boss_at", BossAttackBonus(player)),
                Line("damage_reduction", DamageReduction(player)),
                Line("elite_at", EliteAttackBonus(player)),
                Line("invtime", InvulnerabilitySeconds(player, activeHitDuration)),
                Line("normal_at", NormalAttackBonus(player)),
            };
            return string.Join('\n', lines);
        }

        var value = id.ToLowerInvariant() switch
        {
            "invtime" => InvulnerabilitySeconds(player, activeHitDuration),
            "damage_reduction" => DamageReduction(player),
            "normal_at" => NormalAttackBonus(player),
            "elite_at" => EliteAttackBonus(player),
            "boss_at" => BossAttackBonus(player),
            _ => (decimal?)null,
        };
        return value is decimal shown ? Line(id.ToLowerInvariant(), shown) : "";
    }

    private static int Count<T>(Player? player) where T : class =>
        player?.Relics.OfType<T>().Count() ?? 0;

    private static string Line(string id, decimal value) =>
        id + ": " + value.ToString("0.###", CultureInfo.InvariantCulture);
}
