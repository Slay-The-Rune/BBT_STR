using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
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
    private static int _mistMenuFrames;

    // Only the isolated probe knows this flag. Manual trials hand over on the first player turn.
    private static void WaitForMistTrial()
    {
        if (NGame.Instance?.MainMenu is not { } menu || !menu.IsNodeReady() ||
            ++_mistMenuFrames < 30 || NAssetLoader.Instance.IsProcessing()) return;
        _tree.ProcessFrame -= WaitForMistTrial;
        _ = EnterMistTrial();
    }

    private static async Task EnterMistTrial()
    {
        try
        {
            var saves = SaveManager.Instance;
            var manager = RunManager.Instance;
            Check(!saves.HasRunSave && !manager.IsInProgress, "expected a fresh trial profile");
            saves.MarkFtueAsComplete("combat_rules_ftue");
            saves.MarkFtueAsComplete("shuffle_ftue");
            var player = Player.CreateForNewRun<Ironclad>(UnlockState.all, NetSingleplayerGameService.defaultNetId);
            var acts = ModelDb.ActsByIndex.Select(a => a.First(x => x.IsDefault)).ToArray();
            acts[0] = ModelDb.Act<Underdocks>();
            var game = NGame.Instance!;
            game.ReactionContainer.InitializeNetworking(new NetSingleplayerGameService());
            await game.StartNewSingleplayerRun(player, false, acts, [], "LIVINGFOG", GameMode.Standard, false);
            NMapScreen.Instance?.Close(false);
            var room = ModelDb.Encounter<LivingFogNormal>().ToMutable();
            room.DebugSetRng(95);
            await manager.EnterRoomDebug(RoomType.Monster, model: room);
            var combat = CombatManager.Instance!;
            bool Playing(int turn) => combat.IsInProgress && !combat.PlayerActionsDisabled &&
                combat.DebugOnlyGetState()?.CurrentSide == CombatSide.Player && player.PlayerCombatState?.TurnNumber == turn;
            await Until(() => Playing(1), "no first player turn");
            GD.Print("MIST_READY");
            if (!CommandLineHelper.HasArg("bbt-mist-check")) return;

            var state = combat.DebugOnlyGetState()!;
            var snapshots = CommandLineHelper.HasArg("bbt-mist-shots");
            var hp = player.Creature.CurrentHp;
            for (var round = 1; round <= 5; round++)
            {
                if (round == 5)
                    await CreatureCmd.Kill(state.Enemies.Single(e => e.Monster is GasBomb), force: true);
                manager.ActionQueueSynchronizer.RequestEnqueue(new EndPlayerTurnAction(player, round));
                ShaderMaterial? Skin() => _arena.GetValue(null) is { } arena
                    ? ((Control)ReadKin(arena, "Interior")).GetNodeOrNull<ColorRect>("LivingFogVeil")?.Material as ShaderMaterial
                    : null;
                async Task Capture(params float[] times)
                {
                    if (!snapshots) return;
                    foreach (var t in times)
                    {
                        await Until(() => Skin()?.GetShaderParameter("time_s").AsSingle() >= t, "missing trial frame");
                        using var image = _tree.Root.GetTexture().GetImage();
                        Check(image.SavePng($"user://Mist-{round}-{Mathf.RoundToInt(t * 100):000}.png") == Error.Ok,
                            "trial screenshot");
                    }
                }
                if (round == 2) await Capture(.88f);
                if (round == 3) await Capture(.91f, 1.15f);
                await Until(() => Skin()?.GetShaderParameter("time_s").AsSingle() >= 1.24f, "inactive fog");
                var skin = Skin()!;
                if (round == 2)
                {
                    Invoke(NRun.Instance!.GlobalUi.TopBar.Pause, "OnRelease");
                    await Until(() => manager.IsPaused, "pause did not open");
                    var held = skin.GetShaderParameter("time_s").AsSingle();
                    for (var i = 0; i < 60; ++i) await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
                    Check(held == skin.GetShaderParameter("time_s").AsSingle(), "bombs advanced behind menu");
                    if (NCapstoneContainer.Instance?.CurrentCapstoneScreen is not NCapstoneSubmenuStack stack ||
                        stack.Stack.Peek() is not NPauseMenu menu) throw new InvalidOperationException("pause menu");
                    Invoke(menu, "OnBackOrResumeButtonPressed", menu.GetNode<NPauseMenuButton>("%ButtonContainer/Resume"));
                    GD.Print("MIST_PAUSE 60");
                }
                if (round is 3 or 5)
                    Check((skin.GetShaderParameter("breach_a").AsVector4().Z > 0) == (round == 3), "wrong ram after kill");
                if (round == 1) await Capture(1.95f, 2.67f, 3.8f);
                if (round == 2) await Capture(1.51f, 1.72f, 1.84f, 2.06f);
                if (round == 3) await Capture(1.54f, 2f, 2.29f, 2.62f, 2.89f);
                await Until(() => Playing(round + 1), $"failed to return from round {round}");
                GD.Print($"MIST_PLAYER {round + 1} HP={player.Creature.CurrentHp}");
                if (round % 2 == 1) hp -= 8;
                Check(player.Creature.CurrentHp == hp, $"stationary heart took unexpected damage on turn {round}");
            }
            GD.Print("MIST_PASS");
            _tree.Quit();
        }
        catch (Exception ex)
        {
            GD.PushError($"MIST_FAILED {ex}");
            _tree.Quit(1);
        }
    }
}
