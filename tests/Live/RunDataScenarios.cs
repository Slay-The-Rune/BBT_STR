using System.Text.Json.Nodes;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Multiplayer.Messages.Lobby;
using MegaCrit.Sts2.Core.Multiplayer.Replay;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Unlocks;

public static partial class LiveCombatProbe
{
    private static string? _saveMode;

    private static Type Moss => _mod.GetType("BBT_STR.Events.MossRoomRunState", true)!;
    private static Type Equipment => _mod.GetType("BBT_STR.Equipments.SoulEquipmentRunState", true)!;

    private static object DataOf(Type model, RunState run) =>
        model.GetMethod("Get", Static)!.Invoke(null, [run])!;

    private static void PrepareProgress(RunState run, int index)
    {
        Moss.GetMethod("LockEggTreePianoBgm", Static)!.Invoke(null, [run]);
        Moss.GetMethod("SetAwaitingChoice", Static)!.Invoke(null, [run, true]);
        var moss = DataOf(Moss, run);
        moss.GetType().GetProperty("EggTreeUnlocked")!.SetValue(moss, true);
        moss.GetType().GetProperty("EggTreeBgmRollIndex")!.SetValue(moss, index);
        Equipment.GetMethod("MarkSeekUsed", Static)!.Invoke(null, [run]);
    }

    private static string Progress(RunState run, int expected, bool solo)
    {
        var moss = DataOf(Moss, run);
        var items = DataOf(Equipment, run);
        Check(ReadKin(moss, "EggTreeUnlocked") is true && ReadKin(moss, "AwaitingChoice") is true
            && ReadKin(moss, "EggTreePianoBgmLocked") is true && (int)ReadKin(moss, "EggTreeBgmRollIndex") == expected,
            "Moss room data missing or stale");
        var sequence = new[] { "EliteKind", "RestKind", "ChestKind" }.Select(k => (string)ReadKin(items, k)).ToArray();
        Check(sequence.All(k => k.Length > 0) && sequence.Distinct().Count() == 3 && ReadKin(items, "SeekUsed") is true,
            "equipment order or seek state missing");
        var collected = (List<string>)ReadKin(items, "CollectedKinds");
        Check(collected.SequenceEqual(["Blue", "Green", "Orange"]) && ReadKin(items, "ArchitectCgUnlocked") is true,
            "collected items or unlock lost");
        if (!solo)
            CheckMultiplayerInventory(run);
        return $"{run.Rng.StringSeed}/{expected}/{string.Join(",", sequence)}/{string.Join(",", collected)}";
    }

    private static async Task CheckSaveProcess(string mode)
    {
        var game = NGame.Instance!;
        var manager = RunManager.Instance;
        var saves = SaveManager.Instance;
        RunState run;
        if (mode == "write")
        {
            Check(!saves.HasRunSave, "expected a fresh test profile");
            var actor = Player.CreateForNewRun<Ironclad>(UnlockState.all, NetSingleplayerGameService.defaultNetId);
            var acts = ModelDb.ActsByIndex.Select(a => a.First(x => x.IsDefault)).ToArray();
            game.ReactionContainer.InitializeNetworking(new NetSingleplayerGameService());
            run = await game.StartNewSingleplayerRun(actor, true, acts, [], "BBTRRDATA", GameMode.Standard, false);
            var egg = run.CreateCard(Model<CardModel>("EggCard"), actor);
            await CardPileCmd.Add(egg, PileType.Deck);
            foreach (var name in new[] { "BalletShoes", "BurntPan", "ToughGloves", "CdBagel" })
                await RelicCmd.Obtain(Model<RelicModel>(name).ToMutable(), actor);
            PrepareProgress(run, 17);
        }
        else
        {
            var save = saves.LoadRunSave();
            Check(save.Success && save.SaveData != null, "old profile failed to load");
            run = RunState.FromSerializable(save.SaveData!);
            _ = Progress(run, 17, true);
            game.ReactionContainer.InitializeNetworking(new NetSingleplayerGameService());
            await manager.SetUpSavedSingleplayer(run, save.SaveData!);
            await game.LoadRun(run, save.SaveData!.PreFinishedRoom);
        }

        var owner = run.Players.Single();
        Check(owner.Deck.Cards.Any(c => c.Id.Entry == "BBT_STR_CARD_EGG_CARD") &&
            owner.Relics.Count(r => r.Id.Entry.StartsWith("BBT_STR_RELIC_")) == 4, "lost egg or relics");
        var prior = Progress(run, 17, true);
        await saves.SaveRun(null);
        var read = saves.LoadRunSave();
        Check(read.Success && read.SaveData != null, "missing saved run");
        Check(Progress(RunState.FromSerializable(read.SaveData!), 17, true) == prior, "round trip changed data");
        if (mode == "resume")
            CheckRunPacket(read.SaveData!, prior, true);
        GD.Print($"BBT_SMOKE save {mode} {prior}");
    }

    private static ClientRejoinResponseMessage? _rejoined;

    private static void WatchRejoin()
    {
        // Observe the real response, without changing whether the game admits a running join.
        new Harmony("BBT_STR.Live.Rejoin").Patch(AccessTools.Method(typeof(JoinFlow), "HandleRejoinResponseMessage"),
            prefix: new HarmonyMethod(typeof(LiveCombatProbe), nameof(ObserveResponse)));
    }

    private static void ObserveResponse(ClientRejoinResponseMessage __0) => _rejoined = __0;

    private static void TryReadyLoadedLobby()
    {
        if (NGame.Instance?.MainMenu?.SubmenuStack?.Peek() is not NMultiplayerLoadGameScreen screen ||
            typeof(NMultiplayerLoadGameScreen).GetField("_runLobby", Instance)!.GetValue(screen)
                is not LoadRunLobby { PlayerCount: 2 } lobby)
            return;
        // The host can already see two players while the guest is still switching
        // screens. Wait for its actual ready message so neither side misses a handler.
        if (lobby.NetService.Type == NetGameType.Host &&
            lobby.PlayerIds.Any(id => id != lobby.NetService.NetId && !lobby.IsPlayerReady(id)))
            return;
        GD.Print("BBT_SMOKE loaded lobby " + Progress(RunState.FromSerializable(lobby.Run), 17, false));
        _ready = true;
        lobby.SetReady(true);
    }

    // Give both peers the same starting inventory. Only the host writes the save.
    private static async Task SeedMultiplayerInventory(RunState run)
    {
        var host = run.Players.Single(p => p.NetId == 1);
        var guest = run.Players.Single(p => p.NetId == 1000);
        await CardPileCmd.Add(run.CreateCard(Model<CardModel>("EggCard"), guest), PileType.Deck);
        await RelicCmd.Obtain(Model<RelicModel>("BalletShoes").ToMutable(), host);
        await RelicCmd.Obtain(Model<RelicModel>("BurntPan").ToMutable(), guest);
        await RelicCmd.Obtain(Model<RelicModel>("ToughGloves").ToMutable(), host);
        var bagel = await RelicCmd.Obtain(Model<RelicModel>("CdBagel").ToMutable(), guest);
        bagel.GetType().GetProperty("PayoutIndex")!.SetValue(bagel, 31);
    }

    private static void CheckMultiplayerInventory(RunState run)
    {
        var host = run.Players.Single(p => p.NetId == 1);
        var guest = run.Players.Single(p => p.NetId == 1000);
        var bagel = guest.Relics.Single(r => r.GetType().Name == "CdBagel");
        Check((int)ReadKin(bagel, "PayoutIndex") == 31, "guest payout counter changed");
        Check(guest.Deck.Cards.Count(c => c.Id.Entry == "BBT_STR_CARD_EGG_CARD") == 1, "guest egg missing or duplicated");
        Check(host.Relics.Count(r => r.GetType().Name == "BalletShoes") == 1 &&
            host.Relics.Count(r => r.GetType().Name == "ToughGloves") == 1 &&
            guest.Relics.Count(r => r.GetType().Name == "BurntPan") == 1, "multiplayer equipment ownership changed");
    }

    private static async Task CheckNetworkSave(RunManager manager, RunState run, Player local)
    {
        var host = manager.NetService.Type == NetGameType.Host;
        if (_saveMode == "seed")
        {
            await SeedMultiplayerInventory(run);
            if (host)
            {
                PrepareProgress(run, 17);
                await SaveManager.Instance.SaveRun(null);
                Check(SaveManager.Instance.HasMultiplayerRunSave, "host did not write a multiplayer save");
                GD.Print("BBT_SMOKE multiplayer saved " + Progress(run, 17, false));
            }
            else
                GD.Print("BBT_SMOKE initial guest connected");
            return;
        }

        var expected = Progress(run, 17, false);
        Check(LifecycleAttached(), "saved multiplayer run was not attached");
        var copy = manager.ToSave(null);
        Check(Progress(RunState.FromSerializable(RunManager.CanonicalizeSave(copy, local.NetId)), 17, false) == expected,
            "multiplayer canonicalization changed progress");
        CheckRunPacket(copy, expected, false);
        GD.Print("BBT_SMOKE loaded run " + expected);
        if (_saveMode == "recover")
            manager.ChecksumTracker.ChecksumGenerated += RecordChecksum;
        var marker = _saveMode + "-guest-ready";
        if (!host) File.WriteAllText(marker, "ready");
        await Until(() => File.Exists(marker), "guest not in loaded room");
        if (host)
            manager.ActionQueueSynchronizer.RequestEnqueue(new ConsoleCmdGameAction(local,
                "fight CUBEX_CONSTRUCT_NORMAL 20261119", inCombat: false));
        await Until(() => CombatManager.Instance is { IsInProgress: true, PlayerActionsDisabled: false } combat &&
            combat.DebugOnlyGetState()?.Enemies.Any(c => c.Monster?.GetType().Name == "CubexConstruct") == true,
            "loaded peers did not reach the same combat");
        GD.Print("BBT_SMOKE resumed combat " + Progress(run, 17, false));
        if (_saveMode == "recover")
        {
            await Until(() => local.PlayerCombatState?.TurnNumber == 1
                && !CombatManager.Instance!.PlayerActionsDisabled, "first playable turn");
            manager.ActionQueueSynchronizer.RequestEnqueue(new EndPlayerTurnAction(local, 1));
            await Until(() => local.PlayerCombatState?.TurnNumber == 2
                && !CombatManager.Instance!.PlayerActionsDisabled, "resumed party did not complete a turn");
            GD.Print("BBT_SMOKE recovered turn " + Progress(run, 17, false));
            return;
        }
        if (host)
        {
            PrepareProgress(run, 29);
            Check(Progress(RunState.FromSerializable(copy), 17, false) == expected, "snapshot changed with live state");
            // An abruptly closed ENet peer can take longer than the normal 30s UI deadline.
            var deadline = Time.GetTicksMsec() + 120_000;
            while (manager.RunLobby?.Players.Count > 1 && Time.GetTicksMsec() < deadline)
                await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
            Check(manager.RunLobby?.Players.Count == 1, "guest did not disconnect");
            GD.Print("BBT_SMOKE host ready for rejoin " + Progress(run, 29, false));
        }
    }

    private static void CheckRunPacket(SerializableRun save, string expected, bool solo)
    {
        var anonymous = JsonNode.Parse(JsonSerializationUtility.ToJson(save.Anonymized()))!["_bbt_str"];
        Check(anonymous?["moss_room"]?["EggTreeBgmRollIndex"]?.GetValue<int>() == 17
            && anonymous["moss_room"]!["PrivateProbe"] == null, "anonymized run lost progress or retained private data");
        var writer = new PacketWriter();
        writer.WriteByte(5, 3);
        writer.Write(save);
        writer.WriteUInt(0x52657374);
        var reader = new PacketReader();
        reader.Reset(writer.Buffer[..writer.BytePosition]);
        Check(reader.ReadByte(3) == 5, "packet prefix");
        var received = reader.Read<SerializableRun>();
        Check(reader.ReadUInt() == 0x52657374 && reader.BitPosition == writer.BitPosition,
            "run extension consumed the following field");
        Check(Progress(RunState.FromSerializable(received), 17, solo) == expected, "run wire mismatch");

        var packet = JsonNode.Parse(JsonSerializationUtility.ToJson(received))!;
        Check(packet["_bbt_str"]!["moss_room"]!["PrivateProbe"] == null
            && packet["_ritsulib"]?["run_saved_data"]?["OtherMod"] == null, "private slot reached the network");

        var replay = new CombatReplay { version = "test", gitCommit = "test", serializableRun = save };
        writer.Reset();
        writer.Write(replay);
        reader.Reset(writer.Buffer[..writer.BytePosition]);
        var restored = reader.Read<CombatReplay>();
        Check(Progress(RunState.FromSerializable(restored.serializableRun), 17, solo) == expected
            && restored.events.Count == 0 && restored.checksumData.Count == 0, "replay snapshot or trailing arrays");
        GD.Print("BBT_SMOKE run packet and replay passed");
    }
}
