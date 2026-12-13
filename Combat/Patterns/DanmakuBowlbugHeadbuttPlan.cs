using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;

namespace BBT_STR.Combat.Patterns;

internal sealed record DanmakuBowlbugHeadbuttPlan(
    DanmakuBowlbugHeadbuttPlan.Guard[] Cards, DanmakuBowlbugHeadbuttPlan.Rider[] Riders)
{
    internal record struct Guard(ulong Owner, CardModel Card);
    internal record struct Rider(MonsterModel Monster, string Move);

    private static readonly AccessTools.FieldRef<CombatHistoryEntry, int> HistoryRound =
        AccessTools.FieldRefAccess<CombatHistoryEntry, int>("<RoundNumber>k__BackingField");
    private static readonly AccessTools.FieldRef<CombatHistoryEntry, CombatSide> HistorySide =
        AccessTools.FieldRefAccess<CombatHistoryEntry, CombatSide>("<CurrentSide>k__BackingField");

    internal static readonly Func<BowlbugEgg, int> BiteDamage = AccessTools.MethodDelegate<Func<BowlbugEgg, int>>(
        AccessTools.PropertyGetter(typeof(BowlbugEgg), "BiteDamage"));
    internal static readonly Func<BowlbugNectar, int> NectarDamage = AccessTools.MethodDelegate<Func<BowlbugNectar, int>>(
        AccessTools.PropertyGetter(typeof(BowlbugNectar), "ThrashDamage"));

    internal static DanmakuBowlbugHeadbuttPlan Capture(MonsterModel enemy)
    {
        var combat = enemy.CombatState;
        // One satellite per card play, even if that card granted block several times.
        // Block from relics and powers still absorbs damage, but adds no card.
        var cards = CombatManager.Instance.History.Entries.OfType<BlockGainedEntry>()
            .Where(e => e.Amount > 0 && e.CardPlay != null && HistorySide(e) == CombatSide.Player
                && HistoryRound(e) == combat.RoundNumber)
            .Select(e => e.CardPlay!).Distinct()
            .Select(play => new Guard(play.Player.NetId, play.Card)).ToArray();
        var helpers = enemy is BowlbugRock
            ? combat.Enemies.Where(c => c.IsAlive && IsRider(c.Monster)).OrderBy(c => c.CombatId)
                .Select(c => new Rider(c.Monster!, c.Monster!.NextMove.Id)).ToArray()
            : [];
        return new(cards, helpers);
    }

    internal static bool IsRider(MonsterModel? monster) => monster is BowlbugEgg or BowlbugNectar or BowlbugSilk;
}
