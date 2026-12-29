using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Acts;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.PauseMenu;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Unlocks;

public static partial class LiveCombatProbe
{
    // Test installation only. A fresh single-player profile goes straight to
    // Glory. No overrides after the first lesson and no automatic carving.
    private static void WaitForStudio()
    {
        if (NGame.Instance?.MainMenu is not { } menu || !menu.IsNodeReady() ||
            ++_studioFrames < 30 || NAssetLoader.Instance.IsProcessing()) return;
        _tree.ProcessFrame -= WaitForStudio;
        _ = EnterStudio();
    }

    private static async Task EnterStudio()
    {
        try
        {
            var saves = SaveManager.Instance;
            if (CommandLineHelper.HasArg("bbt-kakaa"))
                new Harmony("BBT_STR.Live.SculptureStudio").Patch(
                    ModType("Patterns.SculptureRules").GetMethod("Pick", Static)!,
                    prefix: new HarmonyMethod(typeof(LiveCombatProbe).GetMethod(nameof(FirstInscription), Static)!));
            Check(!saves.HasRunSave && !RunManager.Instance.IsInProgress, "use a fresh test profile");
            saves.MarkFtueAsComplete("combat_rules_ftue");
            saves.MarkFtueAsComplete("shuffle_ftue");
            var player = Player.CreateForNewRun<Ironclad>(UnlockState.all, NetSingleplayerGameService.defaultNetId);
            var acts = ModelDb.ActsByIndex.Select(a => a.First(x => x.IsDefault)).ToArray();
            acts[2] = ModelDb.Act<Glory>();
            var game = NGame.Instance!;
            game.ReactionContainer.InitializeNetworking(new NetSingleplayerGameService());
            await game.StartNewSingleplayerRun(player, false, acts, [], "MARBLE", GameMode.Standard, false);
            await RunManager.Instance.EnterAct(2, false);
            NMapScreen.Instance?.Close(false);
            var room = ModelDb.Encounter<DevotedSculptorWeak>().ToMutable();
            room.DebugSetRng(301);
            await RunManager.Instance.EnterRoomDebug(RoomType.Monster, model: room);
            _tree.ProcessFrame += StudioTurn;
        }
        catch (Exception ex) { GD.PushError($"Sculpture rehearsal failed: {ex}"); }
    }

    // Only the optional single-player studio shortcut pins the opening design.
    private static bool FirstInscription(int tier, int previous, ref int __result)
    {
        if (tier != 2 || previous != -1) return true;
        __result = 1;
        return false;
    }

    private static void StudioTurn()
    {
        try
        {
            if (CombatManager.Instance is not { IsInProgress: true } manager ||
                manager.DebugOnlyGetState() is not { } combat || combat.Enemies.SingleOrDefault()?.Monster is not DevotedSculptor sculptor)
                return;
            var player = combat.Players.Single();
            if (combat.CurrentSide == CombatSide.Player && !manager.PlayerActionsDisabled &&
                player.PlayerCombatState is { } cards && cards.TurnNumber > _endedRound)
            {
                _endedRound = cards.TurnNumber;
                if (_endedRound > 2 || CommandLineHelper.HasArg("bbt-full"))
                {
                    _tree.ProcessFrame -= StudioTurn;
                    GD.Print($"SCULPTURE_PLAYER round={_endedRound} hp={player.Creature.CurrentHp} next={sculptor.NextMove.Id}");
                    if (CommandLineHelper.HasArg("bbt-check")) _tree.Quit();
                    return;
                }
                if (_endedRound == 2 && int.TryParse(CommandLineHelper.GetValue("bbt-tier"), out int tier))
                    Check(ModType("DanmakuDebugOverride").GetMethod("TrySet", Static)!.Invoke(null, [301, tier]) is true, "invalid tier");
                RunManager.Instance.ActionQueueSynchronizer.RequestEnqueue(new EndPlayerTurnAction(player, _endedRound));
                return;
            }
            if (_endedRound != 2 || _pauseFrames > 60) return;
            var stage = _mod.GetType("BBT_STR.Patches.DevotedSculptorPatch")!.GetMethod("Active", Static)!.Invoke(null, [sculptor]);
            if (stage == null || ReadSculptureField(stage, "_beat").ToString() != "Carve") return;
            if (_pauseFrames == 0)
            {
                if (CommandLineHelper.HasArg("bbt-kakaa"))
                    Check((int)ReadKin(stage, "Design") == 8, "KAKAA! preview was not selected");
                GD.Print($"SCULPTURE_READY tier={ReadSculptureField(stage, "_tier")} seconds={ReadKin(ReadSculptureField(stage, "_rules"), "Seconds")} hp={player.Creature.CurrentHp}");
                if (!CommandLineHelper.HasArg("bbt-check"))
                {
                    _tree.ProcessFrame -= StudioTurn;
                    return;
                }
                _heldTime = (float)ReadSculptureField(stage, "_elapsed");
                Invoke(NRun.Instance!.GlobalUi.TopBar.Pause, "OnRelease");
            }
            if (_pauseFrames++ == 60)
            {
                Check(_heldTime == (float)ReadSculptureField(stage, "_elapsed"), "the clock advanced behind the menu");
                if (NCapstoneContainer.Instance?.CurrentCapstoneScreen is not NCapstoneSubmenuStack stack ||
                    stack.Stack.Peek() is not NPauseMenu menu)
                    throw new InvalidOperationException("The pause menu did not open");
                Invoke(menu, "OnBackOrResumeButtonPressed", menu.GetNode<NPauseMenuButton>("%ButtonContainer/Resume"));
                GD.Print("SCULPTURE_PAUSE held for 60 frames");
            }
        }
        catch (Exception ex)
        {
            _tree.ProcessFrame -= StudioTurn;
            GD.PushError($"Sculpture turn failed: {ex}");
            if (CommandLineHelper.HasArg("bbt-check")) _tree.Quit(1);
        }
    }

    private static float _heldTime;
    private static int _studioFrames, _pauseFrames;
}
