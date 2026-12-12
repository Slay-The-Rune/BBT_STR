using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.ValueProps;

namespace BBT_STR.Combat.Patterns;

internal sealed record DanmakuBowlbugHeadbuttPlan(
    int Block, int Damage, bool FullBlock, int Shield, DanmakuBowlbugHeadbuttPlan.Weight[] Cards,
    DanmakuBowlbugHeadbuttPlan.Rider[] Riders)
{
    internal record struct Weight(CardModel Card, bool Highlight);
    internal record struct Rider(MonsterModel Monster, string Move, int Damage);

    private static readonly AccessTools.FieldRef<CombatHistoryEntry, int> HistoryRound =
        AccessTools.FieldRefAccess<CombatHistoryEntry, int>("<RoundNumber>k__BackingField");
    private static readonly AccessTools.FieldRef<CombatHistoryEntry, CombatSide> HistorySide =
        AccessTools.FieldRefAccess<CombatHistoryEntry, CombatSide>("<CurrentSide>k__BackingField");

    internal static readonly Func<BowlbugEgg, int> BiteDamage = AccessTools.MethodDelegate<Func<BowlbugEgg, int>>(
        AccessTools.PropertyGetter(typeof(BowlbugEgg), "BiteDamage"));
    internal static readonly Func<BowlbugNectar, int> NectarDamage = AccessTools.MethodDelegate<Func<BowlbugNectar, int>>(
        AccessTools.PropertyGetter(typeof(BowlbugNectar), "ThrashDamage"));
    private static readonly Func<BowlbugSilk, int> SilkDamage = AccessTools.MethodDelegate<Func<BowlbugSilk, int>>(
        AccessTools.PropertyGetter(typeof(BowlbugSilk), "ThrashDamage"));

    internal static DanmakuBowlbugHeadbuttPlan Capture(MonsterModel enemy, int damage)
    {
        var combat = enemy.CombatState;
        var players = combat.Players.Where(p => p.Creature.IsAlive).ToArray();
        var stats = players.Select(p =>
        {
            var modified = Hook.ModifyDamage(p.RunState, combat, p.Creature, enemy.Creature, damage,
                ValueProp.Move, null, null, ModifyDamageHookType.All, CardPreviewMode.None, out _);
            return (Player: p, Block: p.Creature.Block, Damage: Math.Max(0, (int)modified));
        }).ToArray();

        // Stable ordering retains the combat seat as the final tie breaker.
        var highest = stats.OrderByDescending(p => p.Block).FirstOrDefault();
        var fullBlock = stats.Where(p => p.Block >= p.Damage)
            .OrderByDescending(p => p.Block).ThenByDescending(p => p.Block - p.Damage).ToArray();
        var reference = fullBlock.Length > 0 ? fullBlock[0] : highest;
        var history = CombatManager.Instance.History.Entries.OfType<BlockGainedEntry>()
            .Where(e => e.Amount > 0 && e.CardPlay != null && HistorySide(e) == CombatSide.Player
                && HistoryRound(e) == combat.RoundNumber).ToArray();
        var contributions = players.Select(player => history.Where(e => e.CardPlay!.Player == player)
            .GroupBy(e => e.CardPlay!)
            .Select(group => (group.Key.Card, Amount: group.Sum(e => e.Amount))).ToArray()).ToArray();
        var soloPresentation = contributions.Count(cards => cards.Length > 0) <= 1;
        var cards = highest.Block == 0 ? [] : contributions.SelectMany((group, seat) =>
            (soloPresentation ? group : group.OrderByDescending(c => c.Amount).Take(1))
            .Select(card => new Weight(card.Card, players[seat] == highest.Player))).ToArray();
        var cardBlock = history.Where(e => e.Receiver == highest.Player?.Creature).Sum(e => e.Amount);

        var riders = enemy is BowlbugRock
            ? combat.Enemies.Where(c => c.IsAlive && IsRider(c.Monster)).OrderBy(c => c.CombatId)
                .Select(c => CaptureRider(c.Monster!)).ToArray()
            : [];
        return new(highest.Block, stats.Length == 0 ? damage : reference.Damage, fullBlock.Length > 0,
            Math.Max(0, highest.Block - cardBlock), cards, riders);
    }

    internal static bool IsRider(MonsterModel? monster) => monster is BowlbugEgg or BowlbugNectar or BowlbugSilk;

    private static Rider CaptureRider(MonsterModel monster)
    {
        var move = monster.NextMove.Id;
        var damage = monster switch
        {
            BowlbugEgg egg when move == "BITE_MOVE" => BiteDamage(egg),
            BowlbugNectar nectar when move is "THRASH_MOVE" or "THRASH2_MOVE" => NectarDamage(nectar),
            BowlbugSilk silk when move == "THRASH_MOVE" => SilkDamage(silk),
            _ => 0,
        };
        return new(monster, move, damage);
    }
}
