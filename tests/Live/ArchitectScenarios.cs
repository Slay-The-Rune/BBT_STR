using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.ValueProps;

public static partial class LiveCombatProbe
{
    // --bbt-act4 on an isolated single-player profile, using the real game turn loop.
    private static async Task CheckActFour()
    {
        try
        {
            await UntilReady(() => NGame.Instance?.MainMenu?.IsNodeReady() == true);
            Engine.TimeScale = 3;
            var menu = NGame.Instance!.MainMenu!;
            Invoke(menu.OpenSingleplayerSubmenu(), "OpenCharacterSelect", new object[] { null! });
            await UntilReady(() => FindSelect(_tree.Root)?.Lobby.Players.Count == 1);
            foreach (string id in new[] { "combat_rules_ftue", "shuffle_ftue", "map_select_ftue",
                         "rest_site_ftue", "merchant_ftue", "combat_reward_ftue", "obtain_relic_ftue" })
                SaveManager.Instance.MarkFtueAsComplete(id);
            FindSelect(_tree.Root)!.Lobby.SetReady(true);

            var manager = RunManager.Instance;
            await UntilReady(() => manager.IsInProgress && !manager.IsChangingRooms &&
                manager.DebugOnlyGetState()?.CurrentRoom != null);
            var run = manager.DebugOnlyGetState()!;
            var player = LocalContext.GetMe(run)!;
            await Delay(1);
            var jump = new ActConsoleCmd().Process(player, ["3"]);
            Check(jump.success, jump.msg);
            await jump.task!;
            await Delay(5);
            await manager.EnterNextAct();
            Check(run.CurrentRoom!.IsVictoryRoom, "Missing Architect dialogue");
            for (int i = 0; i < 8 && run.CurrentRoom?.IsVictoryRoom == true; i++)
            {
                await Delay(4);
                if (run.CurrentRoom?.IsVictoryRoom == true && manager.EventSynchronizer.GetLocalEvent().CurrentOptions.Count > 0)
                    manager.EventSynchronizer.ChooseLocalOption(0);
            }
            await UntilReady(() => run.CurrentActIndex == 3 && run.CurrentRoom is MapRoom);
            await Delay(4);
            var map = new SavedActMap(SerializableActMap.FromActMap(run.Map));
            var point = map.StartingMapPoint;
            var combat = CombatManager.Instance;
            foreach (var type in new[] { MapPointType.RestSite, MapPointType.Shop, MapPointType.Elite, MapPointType.Boss })
            {
                Check(point.PointType == type && !point.CanBeModified, $"Wrong restored point at {point.coord}");
                await manager.EnterMapCoord(point.coord);
                await Delay(2);
                if (type == MapPointType.RestSite)
                {
                    // Exercise the on-disk JSON defaults, including missing empty pools.
                    var saved = SaveManager.Instance.LoadRunSave().SaveData!.Acts[3];
                    var act = ActModel.FromSave(saved);
                    act.ValidateRoomsAfterLoad(run.Rng.UpFront);
                    Check(act.BossEncounter.GetType().Name == "ArchitectFinale" &&
                        act.PullNextEncounter(RoomType.Elite).GetType().Name == "ArchitectElite", "Room set did not persist");
                    point = new SavedActMap(saved.SavedMap!).StartingMapPoint;
                    Check(!point.CanBeModified && point.PointType == type, "Fire changed on disk");
                }
                if (type == MapPointType.Boss)
                    break;
                if (type == MapPointType.Elite)
                {
                    await UntilReady(() => combat.IsInProgress && !combat.PlayerActionsDisabled);
                    var dummy = combat.DebugOnlyGetState()!.Enemies.Single();
                    Check(dummy.Monster?.GetType().Name == "TestDanmakuEnemy", "Missing dummy");
                    await CreatureCmd.Kill(dummy, true);
                    await UntilReady(() => !combat.IsInProgress);
                    await Delay(4);
                }
                point = point.Children.Single();
            }

            await UntilReady(() => combat.IsInProgress);
            var state = combat.DebugOnlyGetState()!;
            var boss = state.Enemies.Single();
            await CreatureCmd.SetMaxAndCurrentHp(player.Creature, 999);
            var context = new ThrowingPlayerChoiceContext();
            Task Hit(Creature target, int damage) =>
                CreatureCmd.Damage(context, target, damage, ValueProp.Move, player.Creature);

            var names = new HashSet<string>();
            for (int round = 1; round <= 15; round++)
            {
                await UntilReady(() => state.RoundNumber == round && state.CurrentSide == CombatSide.Player &&
                    !combat.PlayerActionsDisabled);
                await Delay(2);
                if (round == 15)
                {
                    Check(names.Count == 7 && boss.CurrentHp == 60, "Final phase or damage cap failed");
                    await Hit(boss, 500);
                    break;
                }

                Check(!boss.IsHittable && boss.HpDisplay == HpDisplay.InfiniteWithoutNumbers, "Lost seal");
                Check(boss.Powers.Single(p => p.GetType().Name == "TwistedPlaguePower").Amount == 7 - names.Count,
                    "Wrong remaining vision count");
                if (round == 1)
                {
                    await Hit(boss, 500);
                    Check(boss.CurrentHp == 260, "Damage leaked through seal");
                }
                if (round % 2 == 0 || round == 3)
                {
                    var echo = state.HittableEnemies.Single();
                    Check(echo != boss && !boss.GetCreatureNode()!.Visible, "Architect visible inside vision");
                    // Leave the first vision alive across a turn boundary.
                    if (round != 2)
                    {
                        Check(names.Add(echo.Name), "Repeated vision");
                        await Hit(echo, 500);
                        Check(boss.GetCreatureNode()!.Visible && boss.IsHittable == (names.Count == 7), "Bad return");
                        if (names.Count == 7)
                        {
                            await Hit(boss, 120);
                            await Hit(boss, 500);
                        }
                    }
                }
                else
                    Check(state.HittableEnemies.Count == 0, "Overlapping visions");
                manager.ActionQueueSynchronizer.RequestEnqueue(new EndPlayerTurnAction(player, round));
            }
            await UntilReady(() => !combat.IsInProgress);
            await Delay(4);
            manager.ActChangeSynchronizer.SetLocalPlayerReady();
            await UntilReady(() => manager.History != null);
            Check(manager.History!.Win, "Architect victory was not recorded");
            GD.Print("BBT_SMOKE complete act4");
        }
        catch (Exception error)
        {
            GD.PushError($"BBT_SMOKE failed act4 {error}");
        }
    }

    private static async Task Delay(double seconds) =>
        await _tree.ToSignal(_tree.CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    private static async Task UntilReady(Func<bool> ready)
    {
        for (int attempts = 0; attempts < 450; attempts++)
        {
            if (ready()) return;
            await Delay(0.1);
        }
        throw new TimeoutException("Act IV scenario timed out");
    }
}
