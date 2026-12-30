using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Acts;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.PauseMenu;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Unlocks;

public static partial class LiveCombatProbe
{
    private static bool _boxing;
    private static readonly Dictionary<int, ulong> BoxingSeats = [];
    private static readonly Dictionary<int, (int Punched, int Taken)> BoxingResults = [];
    private static Key _boxingKey;
    private static int _beforeBoxing;
    private static int _boxingTurns;
    private static object? _pausedBox;
    private static int _heldBoxFrame, _boxPause;
    private static bool _expectsVictory;
    private static Task? _setupBox;
    private static readonly Dictionary<ulong,int> PilotHp = [];

    private static void InstallBoxingInput()
    {
        var hook = new Harmony("BBT_STR.Live.Boxing");
        hook.Patch(ModType("Patterns.BoxingStage").GetMethod("Draw", Instance)!,
            postfix: new HarmonyMethod(typeof(LiveCombatProbe).GetMethod(nameof(ObserveBoxer), Static)!));
    }

    private static void BoxingKeyDown(Key key)
    {
        if (key == _boxingKey) return;
        static void Set(Key k, bool down)
        {
            if (k == Key.None) return;
            using var ev = new InputEventKey { Keycode = k, PhysicalKeycode = k, Pressed = down };
            Input.ParseInputEvent(ev);
        }
        Set(_boxingKey, false);
        Set(key, true);
        _boxingKey = key;
    }

    // Test via actual key edges, including a missed second jab. Spectators
    // deliberately press the wrong hand to catch input leaks.
    private static void ObserveBoxer(object __instance)
    {
        var round = __instance.GetType().GetField("_round", Instance)!.GetValue(__instance)!;
        var f = (int)ReadKin(round, "Frame");
        var number = CombatManager.Instance!.DebugOnlyGetState()!.RoundNumber;
        if (ModType("DanmakuGreenSoulTurn").GetProperty("SoloNetId", Static)!.GetValue(null) is not ulong pilot)
            throw new InvalidOperationException("No pilot at the wheel");
        BoxingSeats[number] = pilot;
        BoxingResults[number] = ((int)ReadKin(round, "Connected"), (int)ReadKin(round, "Taken"));
        if (number == 1 && f >= 12 && _boxPause == 0 && CommandLineHelper.HasArg("bbt-boxing-trial") &&
            !CommandLineHelper.HasArg("bbt-duo"))
        {
            _pausedBox = __instance;
            _heldBoxFrame = f;
            _boxPause = 1;
            Invoke(NRun.Instance!.GlobalUi.TopBar.Pause, "OnRelease");
        }
        if (CommandLineHelper.HasArg("bbt-duo")) return;
        if (!(bool)ReadKin(round, "Telegraph"))
        {
            BoxingKeyDown(Key.None);
            return;
        }
        // Drive relative to the actual beat, not the previous build's frame numbers.
        var remaining = (int)ReadKin(round, "ToBeat");
        var exchange = (int)ReadKin(round, "Exchange");
        bool left = (int)ReadKin(round, "Side") < 0;
        bool sweep = (bool)ReadKin(round, "IsSweep");
        bool counter = exchange == 0 || exchange == (number == 2 ? 2 : 1);
        var key = (counter, remaining) switch
        {
            (true, <= 13 and > 10) => left ? Key.Z : Key.X,
            (false, <= 6 and > 3) when number != 2 || exchange != 1 =>
                sweep ? Key.Down : left ? Key.Right : Key.Left,
            _ => Key.None
        };
        BoxingKeyDown(pilot == LocalContext.NetId ? key : f is >= 20 and < 25 ? Key.X : Key.None);
    }

    private static void CheckBoxingTurn(ICombatState state)
    {
        var enemy = state.Enemies.Single();
        int hp = enemy.CurrentHp;
        if (_endedRound == 1)
        {
            _beforeBoxing = hp;
            foreach (var p in state.Players) PilotHp[p.NetId] = p.Creature.CurrentHp;
            return;
        }
        int round = _endedRound-1;
        var seat = BoxingSeats[round];
        var result = BoxingResults[round];
        var pilot = state.Players[(round - 1) % state.Players.Count];
        GD.Print($"BBT_SMOKE Boxing round {round} seat={seat} hp={hp} block={enemy.Block} punches={result.Punched} taken={result.Taken}");
        Check(seat == pilot.NetId, "Boxing seat rotation");
        Check(result.Punched == 2 && result.Taken == (round == 2 ? 1 : 0), "Boxing expected two hits per turn, one missed jab");
        int perHit = CommandLineHelper.HasArg("bbt-boxing-boost") ? 6 :
            CommandLineHelper.HasArg("bbt-boxing-weak") ? 3 : 4;
        Check(hp == _beforeBoxing - 2*perHit*round, $"Expected {perHit} per punch");
        if (round == 1) Check(enemy.Block == 10 * state.Players.Count, "Ready block uses vanilla solo / two-seat scaling");
        foreach (var p in state.Players)
        {
            if (round == 2 && p == pilot) PilotHp[p.NetId] -= 3;
            Check(p.Creature.CurrentHp == PilotHp[p.NetId], "Only the pilot may lose HP");
            if (round == 2) Check(p.Creature.GetPower<FrailPower>() != null, "Fast punch lost its original Frail");
        }
    }

    // Entry point used only in the standalone trial's disposable profile.
    private static void WaitForBoxing()
    {
        if (NGame.Instance?.MainMenu is not { } menu || !menu.IsNodeReady() ||
            ++_studioFrames < 30 || NAssetLoader.Instance.IsProcessing()) return;
        _tree.ProcessFrame -= WaitForBoxing;
        _ = StartBoxing();
    }

    private static async Task StartBoxing()
    {
        try
        {
            var saves = SaveManager.Instance;
            Check(!saves.HasRunSave && !RunManager.Instance.IsInProgress, "fresh trial profile required");
            saves.MarkFtueAsComplete("combat_rules_ftue");
            saves.MarkFtueAsComplete("shuffle_ftue");
            var player = Player.CreateForNewRun<Ironclad>(UnlockState.all, NetSingleplayerGameService.defaultNetId);
            var acts = ModelDb.ActsByIndex.Select(a => a.First(x => x.IsDefault)).ToArray();
            acts[0] = ModelDb.Act<Underdocks>();
            var game = NGame.Instance!;
            game.ReactionContainer.InitializeNetworking(new NetSingleplayerGameService());
            await game.StartNewSingleplayerRun(player, false, acts, [], "BOXING", GameMode.Standard, false);
            await RunManager.Instance.EnterAct(0, false);
            NMapScreen.Instance?.Close(false);
            var room = CommandLineHelper.HasArg("bbt-duo") ? ModelDb.Encounter<PunchOffEventEncounter>().ToMutable()
                : ModelDb.Encounter<PunchConstructNormal>().ToMutable();
            room.DebugSetRng(181);
            if (CommandLineHelper.HasArg("bbt-check")) InstallBoxingInput();
            await RunManager.Instance.EnterRoomDebug(RoomType.Monster, model: room);
            _tree.ProcessFrame += BoxingTrialTurn;
        }
        catch (Exception ex) { GD.PushError($"Boxing trial failed {ex}"); _tree.Quit(1); }
    }

    private static void BoxingTrialTurn()
    {
        try
        {
            var manager = CombatManager.Instance!;
            if (_pausedBox != null && _boxPause++ >= 60)
            {
                var current = _pausedBox.GetType().GetField("_round", Instance)!.GetValue(_pausedBox)!;
                Check(_heldBoxFrame == (int)ReadKin(current, "Frame"), "boxing timer advanced while paused");
                if (NCapstoneContainer.Instance?.CurrentCapstoneScreen is not NCapstoneSubmenuStack stack ||
                    stack.Stack.Peek() is not NPauseMenu menu) throw new InvalidOperationException("pause menu missing");
                _pausedBox = null;
                Invoke(menu, "OnBackOrResumeButtonPressed", menu.GetNode<NPauseMenuButton>("%ButtonContainer/Resume"));
                GD.Print("BOXING_PAUSE held 60 frames");
            }
            if (_expectsVictory && !manager.IsInProgress)
            {
                Check(BoxingResults[1].Punched == 1, "KO should stop on first glove");
                if (ModType("DanmakuPhase").GetProperty("IsSettled", Static)!.GetValue(null) is true)
                {
                    GD.Print("BOXING_KO first hit closed the ring");
                    _tree.Quit();
                }
                return;
            }
            var state = manager.DebugOnlyGetState();
            if (!manager.IsInProgress || state == null || state.CurrentSide != CombatSide.Player || manager.PlayerActionsDisabled ||
                state.Enemies.Count == 0 || state.Enemies.Any(e => e.Monster is not PunchConstruct)) return;
            var me = state.Players.Single();
            if (CommandLineHelper.HasArg("bbt-check") && _boxingTurns == 0)
            {
                _setupBox ??= SetupBoxingTest(state, me);
                if (!_setupBox.IsCompleted) return;
                _setupBox.GetAwaiter().GetResult();
            }
            if (me.PlayerCombatState is not { } cards || cards.TurnNumber <= _boxingTurns) return;
            _endedRound = _boxingTurns = cards.TurnNumber;
            GD.Print($"BOXING_PLAYER round={_boxingTurns} hp={me.Creature.CurrentHp} intent={state.Enemies[0].Monster!.NextMove.Id}");
            if (!CommandLineHelper.HasArg("bbt-check"))
            {
                _tree.ProcessFrame -= BoxingTrialTurn;
                return;
            }
            if (!CommandLineHelper.HasArg("bbt-duo")) CheckBoxingTurn(state);
            if (_boxingTurns >= 4) { _tree.Quit(); return; }
            RunManager.Instance!.ActionQueueSynchronizer.RequestEnqueue(new EndPlayerTurnAction(me, _boxingTurns));
        }
        catch (Exception ex) { GD.PushError($"Boxing trial failed {ex}"); _tree.Quit(1); }
    }

    private static async Task SetupBoxingTest(ICombatState state, Player me)
    {
        var enemy = state.Enemies[0];
        if (CommandLineHelper.HasArg("bbt-boxing-ko"))
        {
            await CreatureCmd.SetCurrentHp(enemy, 4);
            _expectsVictory = true;
        }
        if (CommandLineHelper.HasArg("bbt-boxing-boost"))
        {
            var ctx = new ThrowingPlayerChoiceContext();
            await PowerCmd.Apply<StrengthPower>(ctx, me.Creature, 9m, me.Creature, null);
            await PowerCmd.Remove<ArtifactPower>(enemy);
            await PowerCmd.Apply<VulnerablePower>(ctx, enemy, 9m, me.Creature, null);
            Check(me.Creature.GetPower<StrengthPower>() != null && enemy.GetPower<VulnerablePower>() != null,
                "multipliers were not installed");
            GD.Print("BOXING_BOOST strength 9 vulnerable 9");
        }
        else if (CommandLineHelper.HasArg("bbt-boxing-weak"))
        {
            await PowerCmd.Apply<WeakPower>(new ThrowingPlayerChoiceContext(), me.Creature, 9m, enemy, null);
            GD.Print("BOXING_WEAK weak 9");
        }
    }
}
