using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

public static partial class LiveCombatProbe
{
    private static bool _revive;

    private static void ClickDecision(object popup, string field)
    {
        var button = popup.GetType().GetField(field, Instance)!.GetValue(popup)!;
        var control = (Control)ReadKin(button, "Node");
        Check(control.IsVisibleInTree() && control.MouseFilter == Control.MouseFilterEnum.Stop,
            "decision is not interactive");
        using var mouse = new InputEventMouseButton
        {
            Pressed = true, ButtonIndex = MouseButton.Left, GlobalPosition = control.GetGlobalRect().GetCenter()
        };
        control.EmitSignal(Control.SignalName.GuiInput, mouse);
    }

    private static async Task CheckRevive(RunManager manager, RunState run)
    {
        var service = manager.NetService;
        var host = service.Type == NetGameType.Host;
        var drop = CommandLineHelper.HasArg("bbt-revive-drop");
        var vote = ModType("DanmakuDeathDecisionVoteSync");
        var grace = ModType("DanmakuDeathGraceController");
        var combat = CombatManager.Instance!;
        manager.RunStarted += _ => manager.ChecksumTracker.ChecksumGenerated += RecordChecksum;
        bool Voting(string property) => vote.GetProperty(property, Static)!.GetValue(null) is true;
        string? Choice(int i) => vote.GetMethod("GetVote", Static)!.Invoke(null, [run.Players[i]])?.ToString();
        bool Turn(int number) => combat is { IsInProgress: true, PlayerActionsDisabled: false } &&
            manager.ActionQueueSynchronizer.CombatState == ActionSynchronizerCombatState.PlayPhase &&
            combat.DebugOnlyGetState()?.CurrentSide == CombatSide.Player &&
            run.Players.All(player => player.PlayerCombatState?.TurnNumber == number &&
                player.PlayerCombatState.Hand.Cards.Count > 0);

        // Enter through the real map save point so LoadRun has to reconstruct combat,
        // including both starting hands and a fresh combat synchronization.
        await SeedMultiplayerInventory(run);
        PrepareProgress(run, 17);
        var rooms = (RoomSet)typeof(ActModel).GetField("_rooms", Instance)!.GetValue(run.Act)!;
        rooms.normalEncounters[rooms.normalEncountersVisited] = ModelDb.Encounter<CubexConstructNormal>();
        var point = run.Map.GetAllMapPoints().First(p => p.PointType == MapPointType.Monster);
        // The first map can open before the other peer has installed its drawing handlers.
        File.WriteAllText($"revive-map-{service.NetId}", "ready");
        await Until(() => run.Players.All(p => File.Exists($"revive-map-{p.NetId}")), "map not ready on both peers");
        NMapScreen.Instance?.Close(false);
        await manager.EnterMapCoord(point.coord);
        await Until(() => Turn(1), "no initial combat");
        var location = run.RunLocation;
        string Opening() => string.Join("/", run.Players.Select(p =>
            $"{p.NetId}:{p.Creature.CurrentHp}:" + string.Join(",", p.PlayerCombatState!.Hand.Cards.Select(c => c.Id.Entry))));
        var opening = Opening();
        var progress = Progress(run, 17, false);
        GD.Print($"BBT_SMOKE Revive starting {opening}");
        for (var attempt = 0; attempt <= 2; attempt++)
        {
            _observed = combat.DebugOnlyGetState();
            Check(_observed!.Enemies.Any(e => e.Monster?.GetType().Name == "CubexConstruct"), "encounter changed");
            bool alone = drop && attempt == 2;
            Check(service.IsConnected && ReferenceEquals(service, manager.NetService) &&
                manager.RunLobby?.Players.Count == (alone ? 1 : 2),
                "lost a peer or replaced the connection");
            Check(run.RunLocation == location && opening == Opening() && progress == Progress(run, 17, false),
                "floor, opening hand, HP or shared progress changed");
            Check(LifecycleAttached() && !manager.HasRunEnded && host == SaveManager.Instance.HasMultiplayerRunSave,
                "run is detached, settled or saved by the wrong peer");
            if (attempt > 0)
            {
                GD.Print($"BBT_SMOKE Revive restored {attempt} {location} {Opening()} {progress}");
                if (alone)
                {
                    // Leave a mismatched floor on disk without editing or deleting the save.
                    run.AddVisitedMapCoord(run.Map.GetAllMapPoints().First(p => !run.VisitedMapCoords.Contains(p.coord)).coord);
                }
                else
                {
                    manager.ActionQueueSynchronizer.RequestEnqueue(new EndPlayerTurnAction(LocalContext.GetMe(run)!, 1));
                    await Until(() => Turn(2), "the reloaded party cannot complete a turn");
                    var hp = string.Join(",", run.Players.Select(p => $"{p.NetId}:{p.Creature.CurrentHp}"));
                    GD.Print($"BBT_SMOKE Revive play {attempt} health {hp}");
                }
            }
            PrepareProgress(run, 99);
            if (attempt == 1)
            {
                // The second wipe must come through the normal network hit queue.
                foreach (var player in run.Players)
                    await CreatureCmd.SetMaxHp(player.Creature, 1);
                manager.ActionQueueSynchronizer.RequestEnqueue(new EndPlayerTurnAction(LocalContext.GetMe(run)!, 2));
                await Until(() => _active.GetValue(null) is true, "no danmaku after retry");
            }
            else
            {
                await CreatureCmd.Kill(run.Players[0].Creature, force: true);
                Check(_awaitingVote.GetValue(null) is false && run.Players[1].Creature.IsAlive, "individual death ended combat");
                await CreatureCmd.Kill(run.Players[1].Creature, force: true);
            }
            await Until(() => _popup.GetValue(null) != null && Voting("IsOpen"), "missing vote");
            var popup = _popup.GetValue(null)!;
            Check(!manager.HasRunEnded && Voting("CanRetry") != alone, "invalid retry availability");
            GD.Print($"BBT_SMOKE Revive wipe {attempt}");
            if (attempt == 2)
            {
                if (alone)
                {
                    Invoke(popup, "OnRetryPressed");
                    Check(Choice(0) == null && Voting("IsOpen"), "stale save was accepted");
                    GD.Print("BBT_SMOKE Revive stale floor rejected");
                }
                ClickDecision(popup, "_giveUpButton");
                await Until(() => manager.HasRunEnded && !LifecycleAttached(), "give up did not settle");
                Check(!SaveManager.Instance.HasMultiplayerRunSave, "loss did not clear host save");
                GD.Print("BBT_SMOKE Revive give up passed");
                return;
            }

            // Alternate the first voter. Wait until the other machine sees their
            // changed vote before submitting the second player's deciding vote.
            var first = drop ? 0 : attempt;
            var votedAt = Time.GetTicksMsec();
            if (run.Players[first].NetId == service.NetId)
            {
                ClickDecision(popup, "_giveUpButton");
                Check(Choice(first) == "GiveUp", "missing first vote");
                ClickDecision(popup, "_retryButton");
                ClickDecision(popup, "_retryButton");
                Check(Choice(first) == "Retry", "vote change or duplicate failed");
            }
            else
            {
                await Until(() => Choice(first) == "Retry", "remote vote change missing");
                if (drop && attempt == 1)
                {
                    _tree.ProcessFrame -= DeliverKin;
                    KinQueue.Clear();
                    service.Disconnect(NetError.Quit, now: true);
                    GD.Print("BBT_SMOKE Revive guest left vote");
                    return;
                }
                if (CommandLineHelper.HasArg("bbt-revive-shots"))
                {
                    await _tree.ToSignal(_tree.CreateTimer(1.3), SceneTreeTimer.SignalName.Timeout);
                    using var image = _tree.Root.GetTexture().GetImage();
                    Check(image.SavePng("user://Revive-vote.png") == Error.Ok, "vote screenshot");
                }
                if (!drop)
                    ClickDecision(popup, "_retryButton");
            }
            if (drop && attempt == 0)
            {
                await _tree.ToSignal(_tree.CreateTimer(18, ignoreTimeScale: true), SceneTreeTimer.SignalName.Timeout);
                Check(!host || Voting("IsOpen"), "first vote settled before timeout");
            }
            await Until(() => manager.DebugOnlyGetState() is { CurrentRoom: CombatRoom } current &&
                !ReferenceEquals(run, current) && grace.GetProperty("IsRetryInProgress", Static)!.GetValue(null) is false,
                "retry did not load the floor");
            run = manager.DebugOnlyGetState()!;
            if (drop && host)
            {
                var elapsed = Time.GetTicksMsec() - votedAt;
                Check(attempt == 0 ? elapsed >= 19000 : elapsed < 19000, "bad timeout or disconnected voter still counted");
                GD.Print($"BBT_SMOKE Revive host restored after {elapsed}ms");
            }
            await Until(() => Turn(1), "retry did not return to the first player turn");
        }
    }
}
