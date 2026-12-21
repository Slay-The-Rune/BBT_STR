using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.RestSite;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

public static partial class LiveCombatProbe
{
    private static async Task CheckContentRooms(RunState run, Player player)
    {
        var manager = RunManager.Instance;
        var saves = SaveManager.Instance;
        async Task Frames(int count)
        {
            for (int i = 0; i < count; i++)
                await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
        }
        async Task Shot(string name)
        {
            if (!CommandLineHelper.HasArg("bbt-settings-shots")) return;
            await Frames(20);
            using var image = _tree.Root.GetTexture().GetImage();
            Check(image.SavePng($"user://RR-{name}.png") == Error.Ok, name + " screenshot");
        }
        async Task<EventModel> Enter(string source, string expected, bool ancient = false)
        {
            NMapScreen.Instance?.Close(false);
            var ev = Model<EventModel>(source);
            await manager.EnterRoomDebug(RoomType.Event, ancient ? MapPointType.Ancient : MapPointType.Unknown, ev);
            await Until(() => NEventRoom.Instance?.Layout != null && manager.EventSynchronizer.Events.Any()
                && manager.EventSynchronizer.GetLocalEvent().GetType().Name == expected, "event entry " + expected);
            await Frames(30);
            var local = manager.EventSynchronizer.GetLocalEvent();
            Check(local.CurrentOptions.Any() && local.CurrentOptions.All(o =>
                o.TextKey.StartsWith(local.Id.Entry + ".pages.", StringComparison.Ordinal)), "option keys " + expected);
            GD.Print($"BBT_SMOKE room {expected} options={local.CurrentOptions.Count}");
            await Shot(expected);
            return local;
        }
        var moss = await Enter("MossRoom", "MossRoom");
        Check(moss.IsShared && moss.CurrentOptions.Count == 2, "moss room choices");
        await saves.SaveRun(run.CurrentRoom);
        var egg = await Enter("MossRoom", "MossEggTree");
        Check(NEventRoom.Instance!.FindChild("MossEggTreeVfx", true, false) != null, "egg tree VFX");
        var gift = egg.CurrentOptions.ToList().FindIndex(o => o.TextKey.EndsWith(".ACCEPT_GIFT"));
        Check(gift >= 0, "missing gift");
        NEventRoom.Instance.OptionButtonClicked(egg.CurrentOptions[gift], gift);
        await Until(() => egg.IsFinished && player.Deck.Cards.Any(c => c.GetType().Name == "EggCard"),
            "egg was not granted");

        var debug = _mod.GetType("BBT_STR.Equipments.SoulEquipmentDebug", true)!;
        var toggle = debug.GetMethod("Toggle", Static)!;
        Check(toggle.Invoke(null, null) is true, "enable six SOUL debug content");
        var inventory = NRun.Instance!.GlobalUi.RelicInventory;
        var oldCount = inventory.RelicNodes.Count;
        var count = player.Relics.Count;
        var seek = RestSiteOption.Generate(player).Single(o => o.OptionId == "SEEK");
        Check(await seek.OnSelect(), "seek grant");
        await Frames(20);
        Check(player.Relics.Count == count + 1 && inventory.RelicNodes.Count == oldCount,
            "equipment must only appear on its own bar");
        Check(NRun.Instance.FindChild("SoulEquipmentIcon-*", true, false) != null, "equipment top bar missing");
        await RelicCmd.Obtain(Model<RelicModel>("CdBagel").ToMutable(), player);
        await Frames(15);
        Check(inventory.RelicNodes.Count == oldCount + 1 &&
            inventory.RelicNodes.Last().Relic.Model.GetType().Name == "CdBagel", "ordinary relic after hidden equipment");
        Check(toggle.Invoke(null, null) is false, "disable six SOUL debug content");
        GD.Print("BBT_SMOKE equipment and standard relic inventory passed");

        var flower = await Enter("Flowery", "Flowery", true);
        Check(flower.CurrentOptions.Count == 3 && flower.CurrentOptions.Select(o => o.Relic!.Id).Distinct().Count() == 3,
            "Flowery did not offer three distinct relics");
        var relicId = flower.CurrentOptions[0].Relic!.Id;
        NEventRoom.Instance!.OptionButtonClicked(flower.CurrentOptions[0], 0);
        await Until(() => flower.IsFinished && player.Relics.Any(r => r.Id == relicId), "ancient relic grant");
        GD.Print("BBT_SMOKE native shared events, egg and Flowery passed");
    }
}
