using System.Reflection;
using BBT_STR.Cards;
using BBT_STR.Combat;
using BBT_STR.Relics;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Extensions;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Models.Events;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using static BBT_STR.Events.ProphecyRules;

namespace BBT_STR.Events;

internal sealed record ForetoldCard(ModelId Id, string Name, CardType Type, bool Upgraded);
internal sealed record ForetoldFight(ModelId Id, string Name, string Party, bool Variable, bool Danmaku);
internal sealed record ForetoldRelic(ModelId Id, string Name);
internal sealed record ForetoldAncient(int Act, ModelId? Id, string Name, ForetoldRelic[] Gifts);

// No callbacks, live game models, mutable piles or RNGs escape into the portrait.
internal sealed record ProphecyReading(
    Draw<ForetoldCard>[] Hand, Draw<ForetoldCard>[] EliteHand,
    ForetoldFight[] Normal, ForetoldFight[] Elite, ForetoldAncient[] Ancients)
{
    internal static ProphecyReading Capture(Player owner)
    {
        var run = owner.RunState;
        var (normal, elite) = Read("rooms", () =>
        {
            var rooms = run.Act.ToSave().SerializableRooms;
            return (Fights(run, Peek(rooms.NormalEncounterIds, rooms.NormalEncountersVisited)),
                    Fights(run, Peek(rooms.EliteEncounterIds, rooms.EliteEncountersVisited)));
        }, (Array.Empty<ForetoldFight>(), Array.Empty<ForetoldFight>()));
        var (hand, eliteHand) = Read("hand", () => OpeningHand(owner,
            normal.FirstOrDefault()?.Danmaku == true, elite.FirstOrDefault()?.Danmaku == true),
            (Array.Empty<Draw<ForetoldCard>>(), Array.Empty<Draw<ForetoldCard>>()));

        var ancients = new List<ForetoldAncient>();
        for (var i = run.CurrentActIndex + 1; i < Math.Min(run.Acts.Count, run.CurrentActIndex + 3); i++)
        {
            var index = i;
            var hidden = new ForetoldAncient(index + 1, null, Prophecy.Text("UNKNOWN"), []);
            ancients.Add(Read($"act {i + 1}", () =>
            {
                var id = run.Acts[index].ToSave().SerializableRooms.AncientId;
                if (id == null || ModelDb.GetByIdOrNull<AncientEventModel>(id) is not { } ancient)
                    return hidden;
                var gifts = Read<ForetoldRelic[]>(id.Entry, () => Gifts(owner, index, ancient), []);
                return new ForetoldAncient(index + 1, id, ancient.Title.GetFormattedText(), gifts);
            }, hidden));
        }
        return new(hand, eliteHand, normal, elite, ancients.ToArray());
    }

    private static T Read<T>(string part, Func<T> read, T fallback)
    {
        try { return read(); }
        catch (Exception error)
        {
            // An unsupported mod or a changed game API must not strand a player after paying.
            MainFile.Logger.Warn($"Prophecy: cannot preview {part} ({error.GetBaseException().Message}).");
            return fallback;
        }
    }

    internal string Describe(ProphecyPage page)
    {
        var unknown = Prophecy.Text("UNKNOWN");
        static string ListCards(Draw<ForetoldCard>[] cards) =>
            string.Join(" · ", cards.Select(d => (d.Extra ? "↳ " : "") + d.Value.Name));
        string Foes(ForetoldFight[] fights) => fights.Length == 0 ? unknown :
            string.Join(" → ", fights.Select(f => f.Name + (f.Variable ? "…" : "")));

        return page switch
        {
            ProphecyPage.Hand when Hand.Length > 0 => ListCards(Hand)
                + (EliteHand.Length > 0 ? "\n" + Prophecy.Text("ELITE") + " · " + ListCards(EliteHand) : "")
                + (Hand.Any(c => c.Extra) ? "\n" + Prophecy.Text("CHAIN") : ""),
            ProphecyPage.Encounters => $"{Prophecy.Text("NORMAL")}    {Foes(Normal)}\n{Prophecy.Text("ELITE")}    {Foes(Elite)}",
            ProphecyPage.Ancients when Ancients.Length > 0 => string.Join("\n", Ancients.Select(a =>
                $"{a.Act:00}  {a.Name}   " + (a.Gifts.Length == 0 ? unknown : string.Join(" · ", a.Gifts.Select(r => r.Name))))),
            _ => unknown
        };
    }

    private static (Draw<ForetoldCard>[], Draw<ForetoldCard>[]) OpeningHand(Player owner,
        bool normalDanmaku, bool eliteDanmaku)
    {
        var run = owner.RunState;
        var rng = new Rng(run.Rng.Shuffle.ToSerializable());
        // All players shuffle before start-of-combat effects. They share one shuffle stream.
        var piles = run.Players.Select(p => (Player: p, Cards: p.Deck.Cards.ToList().UnstableShuffle(rng))).ToList();
        foreach (var (player, pile) in piles)
            foreach (var tea in player.Relics.OfType<TeaOfDiscourtesy>().Where(t => !t.IsUsedUp && !t.IsMelted))
                for (var i = 0; i < tea.DynamicVars["DazedCount"].IntValue; i++)
                    pile.Insert(rng.NextInt(pile.Count + 1), ModelDb.Card<Dazed>());

        int count = MegaCrit.Sts2.Core.Combat.CombatManager.baseHandDrawCount;
        int eliteBonus = 0, occupied = 0;
        bool preventExtraDraws = false;
        var downgraded = new Dictionary<CardModel, CardModel>();
        foreach (var relic in owner.Relics.Where(r => !r.IsMelted))
        {
            switch (relic)
            {
                case BagOfPreparation or RingOfTheSnake or RingOfTheDrake or Fiddle or PaelsBlood or SneckoEye:
                    preventExtraDraws |= relic is Fiddle;
                    count += relic.DynamicVars.Cards.IntValue;
                    break;
                case BigMushroom:
                    count -= relic.DynamicVars.Cards.IntValue;
                    break;
                case BoomingConch:
                    eliteBonus += relic.DynamicVars.Cards.IntValue;
                    break;
                case Pendulum pendulum when pendulum.TurnsSeen + 1 == relic.DynamicVars["Turns"].IntValue:
                case PollinousCore core when core.TurnsSeen + 1 >= relic.DynamicVars["Turns"].IntValue:
                    count += relic.DynamicVars.Cards.IntValue;
                    break;
                case RadiantPearl:
                    occupied += relic.DynamicVars.Cards.IntValue;
                    break;
                case Toolbox:
                    occupied++;
                    break;
                case WindChime:
                    var transformations = new Rng(owner.PlayerRng.Transformations.ToSerializable());
                    foreach (var chosen in WindChime.SelectDowngrades(owner.Deck.Cards, transformations))
                    {
                        // Recreate just this card at one level lower. Keep enchantments and multi-upgrades.
                        var save = chosen.ToSerializable();
                        save.CurrentUpgradeLevel--;
                        downgraded[chosen] = CardModel.FromSerializable(save);
                    }
                    break;
            }
        }

        var ordered = piles.First(p => p.Player == owner).Cards.Select(c =>
        {
            var value = downgraded.GetValueOrDefault(c, c);
            return new Card<ForetoldCard>(new(c.Id, value.Title, value.Type, value.IsUpgraded),
                value.Keywords.Contains(CardKeyword.Innate), c.Enchantment?.ShouldStartAtBottomOfDrawPile == true,
                c is EggCard ? c.DynamicVars.Cards.IntValue : 0);
        }).ToList();
        // ACT is generated before the draw, so it takes one slot but is not itself a draw.
        Draw<ForetoldCard>[] Draws(int n, bool danmaku) => Opening(ordered, n, CardPile.MaxCardsInHand,
            occupied + (danmaku ? 1 : 0), preventExtraDraws).ToArray();
        var first = Draws(count, normalDanmaku);
        var extra = eliteBonus == 0 && normalDanmaku == eliteDanmaku ? [] : Draws(count + eliteBonus, eliteDanmaku);
        return (first, first.SequenceEqual(extra) ? [] : extra);
    }

    private static ForetoldFight[] Fights(IRunState run, ModelId[] ids) =>
        ids.Select((id, offset) =>
        {
            var unknown = Prophecy.Text("UNKNOWN");
            var model = ModelDb.GetByIdOrNull<EncounterModel>(id);
            if (model == null)
                return new ForetoldFight(id, unknown, unknown, true, false);
            var name = model.Title.Exists() ? model.Title.GetFormattedText() : unknown;
            // Do not execute an arbitrary custom encounter generator during a preview.
            if (model.GetType().Assembly != typeof(EncounterModel).Assembly)
                return new ForetoldFight(id, name, unknown, true, false);
            var (party, danmaku) = Read(id.Entry, () =>
            {
                var preview = model.ToMutable();
                // Each row assumes the corresponding room type on the next three floors.
                var floor = run.TotalFloor + offset + 1;
                preview.DebugSetRng(unchecked(run.Rng.Seed + (ulong)floor + StringHelper.GetDeterministicHashCode(id.Entry)));
                preview.GenerateMonstersWithSlots(run);
                var members = string.Join(" · ", preview.MonstersWithSlots.Select(m => m.Item1)
                    .GroupBy(m => m.Id).Select(g => g.First().Title.GetFormattedText() +
                        (g.Count() > 1 ? $" ×{g.Count()}" : "")));
                return (members, preview.MonstersWithSlots.Any(m => DanmakuMonsterKinds.IsDanmakuMonster(m.Item1)));
            }, (unknown, false));
            bool variable = model is RubyRaidersNormal or FlyconidNormal or SlitheringStranglerNormal
                or SlimesWeak or SlimesNormal or TwoTailedRatsNormal;
            return new ForetoldFight(id, name, party, variable, danmaku);
        }).ToArray();

    private static ForetoldRelic[] Gifts(Player owner, int act, AncientEventModel model)
    {
        if (model is not (Tanx or Vakuu or Pael or Darv or Tezcatara or Orobas or Nonupeipe or Flowery))
            return [];

        // Build a separate inventory and all RNG streams. In particular Darv's Dusty Tome
        // consumes the owner's reward stream and Orobas can create a card during option setup.
        var run = owner.RunState;
        var copy = RunState.FromSerializable(new SerializableRun
        {
            Acts = run.Acts.Select(a => a.ToSave()).ToList(),
            Players = run.Players.Select(p => p.ToSerializable()).ToList(),
            CurrentActIndex = act,
            GameMode = run.GameMode,
            IsCustomGame = run.IsCustomGame,
            Ascension = run.AscensionLevel,
            Modifiers = run.Modifiers.Select(m => m.ToSerializable()).ToList(),
            SerializableRng = run.Rng.ToSerializable(),
            SerializableOdds = run.Odds.ToSerializable(),
            SerializableSharedRelicGrabBag = run.SharedRelicGrabBag.ToSerializable(),
            ExtraFields = run.ExtraFields.ToSerializable()
        });
        var viewer = copy.Players[run.GetPlayerSlotIndex(owner)];
        var preview = model.ToMutable();
        // Never call BeginEvent (healing, history, room and UI hooks). Only roll the isolated
        // option pool. Invoking the virtual method keeps the installed game's filters and mod pools.
        typeof(EventModel).GetProperty(nameof(EventModel.Owner))!.SetValue(preview, viewer);
        typeof(EventModel).GetProperty(nameof(EventModel.Rng))!.SetValue(preview, new Rng(viewer, model.Id));
        var generate = typeof(AncientEventModel).GetMethod("GenerateInitialOptionsWrapper",
            BindingFlags.NonPublic | BindingFlags.Instance, null, Type.EmptyTypes, null);
        if (generate?.Invoke(preview, null) is not IReadOnlyList<EventOption> choices)
            return [];
        return choices.Take(3).Select(option => option.Relic is { } relic
            ? new ForetoldRelic(relic.Id, relic.Title.GetFormattedText())
            : new ForetoldRelic(ModelId.none, Prophecy.Text("UNKNOWN"))).ToArray();
    }
}
