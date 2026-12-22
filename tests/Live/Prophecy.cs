using System.Collections;
using System.Reflection;
using System.Text.Json;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.CardSelection;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Settings;

public static partial class LiveCombatProbe
{
    private static bool _prophecy;
    private static Task? _prophecyCheck;

    private static async Task CheckProphecy(RunManager manager, RunState run, Player local)
    {
        const string id = "BBT_STR_EVENT_PROPHECY";
        bool host = manager.NetService.Type == NetGameType.Host;
        var events = manager.EventSynchronizer;
        var json = new JsonSerializerOptions { IncludeFields = true };
        string State() => JsonSerializer.Serialize(new
        {
            Rng = run.Rng.ToSerializable(),
            Players = run.Players.Select(p => p.PlayerRng.ToSerializable()),
            Rooms = run.Acts.Select(a => a.ToSave().SerializableRooms)
        }, json);
        string Party() => string.Join(" | ", run.Players.Select(p =>
            $"{p.Creature.CurrentHp}/{p.Creature.MaxHp} " + string.Join(',', p.Deck.Cards.Select(c => c.Id.Entry))));
        static object? Property(object obj, string name) =>
            obj.GetType().GetProperty(name, Instance | BindingFlags.Public)!.GetValue(obj);
        static IEnumerable<object> Items(object obj, string name) => ((IEnumerable)Property(obj, name)!).Cast<object>();
        async Task Frames(int count)
        {
            for (int i = 0; i < count; i++)
                await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
        }
        async Task Wait(Func<bool> done, string step)
        {
            for (int i = 0; i < 1800 && !done(); i++)
                await Frames(1);
            Check(done(), $"Timed out during {step}");
        }
        void Command(string text)
        {
            if (host)
                manager.ActionQueueSynchronizer.RequestEnqueue(new ConsoleCmdGameAction(local, text, inCombat: false));
        }
        async Task<EventModel> Enter(EventModel? previous)
        {
            await Frames(60);
            NMapScreen.Instance?.Close(false);
            Command("event " + id);
            await Wait(() => run.CurrentRoom is EventRoom && events.Events.Count() == 2
                && events.Events.All(e => e != previous && e.Id.Entry == id && !e.IsFinished && e.CurrentOptions.Count == 2)
                && NEventRoom.Instance?.Layout?.OptionButtons.Any() == true, "event entry");
            NMapScreen.Instance?.Close(false);
            await Frames(35);
            Check(NEventRoom.Instance!.FindChild("ProphecyGlass", true, false) != null,
                "missing prophecy portrait animation");
            return events.GetLocalEvent();
        }
        async Task Choose(EventModel ev, string name)
        {
            int index = ev.CurrentOptions.ToList().FindIndex(o => o.TextKey.EndsWith("." + name));
            Check(index >= 0 && !ev.CurrentOptions[index].IsLocked, $"Cannot choose {name}");
            NEventRoom.Instance!.OptionButtonClicked(ev.CurrentOptions[index], index);
            await Frames(35);
        }

        // The host can finish loading the map well before its guest. Let the local runner
        // release both probes together before sending the first room-targeted action.
        await Wait(() => run.CurrentRoom != null && !manager.NetService.IsGameLoading, "initial map");
        GD.Print("BBT_SMOKE prophecy map ready");
        var ready = Path.Combine(Path.GetDirectoryName(OS.GetExecutablePath())!, "prophecy-ready");
        await Wait(() => File.Exists(ready), "both peers on map");

        // The console command bypasses random event selection. Test the real picker on a copy first.
        await CheckProphecyEligibility(RunState.FromSerializable(manager.ToSave(null)), id);

        // Both paths in the same room. The non-local player must never own the local forecast.
        var first = await Enter(null);
        int hp = local.Creature.CurrentHp, max = local.Creature.MaxHp;
        var original = local.Deck.Cards.ToArray();
        await Choose(first, host ? "LISTEN" : "SHATTER");
        if (host)
        {
            await Wait(() => Property(first, "Reading") != null, "first reading");
            await Choose(first, "LEAVE");
        }
        else
        {
            if (SaveManager.Instance.PrefsSave.FastMode != FastModeType.Instant)
            {
                await Wait(() => Property(first, "Page")?.ToString() == "Cracked", "frozen glass");
                await Wait(() => Property(first, "Page")?.ToString() == "Shattered", "falling glass");
                GD.Print("BBT_SMOKE prophecy crack and fall before selection");
            }
            await Wait(() => FindTransform(_tree.Root) != null, "transformation");
            await Frames(35);
            var screen = FindTransform(_tree.Root)!;
            var card = original.First(c => c.IsTransformable && c.Type != CardType.Quest);
            Invoke(screen, "OnCardClicked", card);
            await Frames(35);
            Invoke(screen, "CompleteSelection", new object[] { null! });
        }
        await Wait(() => events.Events.All(e => e.IsFinished), "mixed choices");
        Check(local.Creature.CurrentHp == (host ? Math.Min(hp, max - 10) : hp - 10)
            && local.Creature.MaxHp == max - (host ? 10 : 0), "Incorrect cost");
        Check(local.Deck.Cards.Count == original.Length && local.Deck.Cards.Except(original).Count() == (host ? 0 : 1),
            "Incorrect transformation count");
        Check(events.Events.All(e => (Property(e, "Reading") != null) == (host && e == first)), "Forecast leaked");
        GD.Print("BBT_SMOKE prophecy mixed " + Party());

        // Both readers now share a shuffle stream. Only the host reviews the last page.
        var second = await Enter(first);
        var before = State();
        max = local.Creature.MaxHp;
        await Choose(second, "LISTEN");
        await Wait(() => Property(second, "Reading") != null, "second reading");
        var reading = Property(second, "Reading")!;
        Check(Items(reading, "Normal").Count() == 3 && Items(reading, "Elite").Count() == 3
            && Items(reading, "Ancients").Count() == 2, "Incomplete forecast");
        var predicted = Items(reading, "Hand").Select(d => (ModelId)Property(Property(d, "Value")!, "Id")!).ToArray();
        if (host)
        {
            foreach (string option in new[] { "NEXT", "NEXT", "BACK", "NEXT", "AGAIN" })
                await Choose(second, option);
        }
        await Choose(second, "LEAVE");
        await Wait(() => events.Events.All(e => e.IsFinished), "readers leaving");
        Check(before == State() && local.Creature.MaxHp == max - 10 && ReferenceEquals(Property(second, "Reading"), reading),
            "Review changed the reading, cost, queues or RNG");
        Check(events.Events.All(e => (Property(e, "Reading") != null) == (e == second)),
            "Unexpected multiplayer preview");
        GD.Print("BBT_SMOKE prophecy read " + Party());

        await Frames(60);
        var next = run.Act.PullNextEncounter(RoomType.Monster).Id;
        Check(next.Equals(Property(Items(reading, "Normal").First(), "Id")), "Wrong next encounter");
        Command("fight " + next.Entry);
        var combat = CombatManager.Instance;
        await Wait(() => combat.IsInProgress && !combat.PlayerActionsDisabled && local.PlayerCombatState?.TurnNumber == 1
            && combat.History.Entries.OfType<CardDrawnEntry>().Any(e => e.Card.Owner == local), "opening draw");
        await Frames(120);
        var actual = combat.History.Entries.OfType<CardDrawnEntry>().Where(e => e.Card.Owner == local)
            .Select(e => e.Card.Id).ToArray();
        Check(predicted.Length != 0 && predicted.SequenceEqual(actual), "Local opening draw differs from prediction");
        GD.Print($"BBT_SMOKE prophecy matched {actual.Length} opening draws");
    }

    private static async Task CheckProphecyEligibility(RunState copy, string id)
    {
        var prophecy = ModelDb.AllEvents.Single(e => e.Id.Entry == id);
        var first = copy.Players[0].Creature;
        var second = copy.Players[1].Creature;
        first.SetMaxHpInternal(90);
        second.SetMaxHpInternal(80);

        void CheckParty(int hp1, int hp2, bool expected)
        {
            first.SetCurrentHpInternal(hp1);
            second.SetCurrentHpInternal(hp2);
            var other = copy.Act.AllEvents.First(e => e.Id != prophecy.Id
                && !copy.VisitedEventIds.Contains(e.Id) && e.IsAllowed(copy));
            var rooms = new RoomSet { events = { prophecy, other } };
            rooms.EnsureNextEventIsValid(copy);
            Check((rooms.NextEvent == prophecy) == expected,
                $"Prophecy eligibility at {hp1}/{first.MaxHp} and {hp2}/{second.MaxHp}");
        }

        CheckParty(30, 27, true);
        CheckParty(29, 80, false);
        CheckParty(90, 26, false);
        CheckParty(30, 0, true);
        CheckParty(0, 0, false);
        first.SetMaxHpInternal(1);
        CheckParty(1, 80, false);
        var forced = prophecy.ToMutable();
        await forced.BeginEvent(copy.Players[0], null, false);
        var leave = forced.CurrentOptions.Single();
        Check(!leave.IsLocked && leave.TextKey.EndsWith(".LEAVE"), "Only leave is safe at 1/1 HP");
        await leave.Chosen();
        Check(forced.IsFinished && first.CurrentHp == 1 && first.MaxHp == 1, "Forced entry charged HP");

        first.SetMaxHpInternal(10);
        CheckParty(10, 80, false);
        first.SetMaxHpInternal(11);
        CheckParty(3, 80, false);
        CheckParty(4, 80, true);
        CheckParty(11, 80, true);
        second.SetMaxHpInternal(1);
        CheckParty(11, 1, false);
        CheckParty(11, 0, true);
        GD.Print("BBT_SMOKE prophecy HP thresholds, dead players and safe exit at 1/1 passed");
    }

    private static NDeckTransformSelectScreen? FindTransform(Node node)
    {
        if (node is NDeckTransformSelectScreen { Visible: true } screen)
            return screen;
        foreach (var child in node.GetChildren())
            if (FindTransform(child) is { } found)
                return found;
        return null;
    }
}
