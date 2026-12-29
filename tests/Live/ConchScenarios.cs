using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Acts;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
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
    private static bool _conch, _conchSolo, _touchedOil, _checkedDepth, _checkedRegion;
    private static readonly string[] Sequence = ["", "OIL_SPRAY_MOVE", "SLAM_MOVE", "RAGE_MOVE", "OIL_SPRAY_MOVE"];
    private static readonly List<object> ConchDrops = [];
    private static readonly Dictionary<ulong, int> ConchHp = [];
    private static readonly HashSet<string> ConchShots = [];
    private static int _charges;
    private static bool _sawWake, _sawSpread, _sawDribble;
    private static object? _spinner;
    private static int _conchPause, _conchStartup;
    private static float _conchClock, _conchSurface;

    private static void PrepareConch() =>
        new Harmony("BBT_STR.Live.Conch").Patch(ModType("Patterns.SludgeSpinnerPattern").GetMethod("Spawn", Instance)!,
            postfix: new HarmonyMethod(typeof(LiveCombatProbe).GetMethod(nameof(OnConchSpawn), Static)!));

    private static void OnConchSpawn(object __instance, string __0, Vector2 __1, int __4, object __result)
    {
        _spinner = __instance;
        if (__0 == "spinner_shell") _charges++;
        else ConchDrops.Add(__result);
        var key = ReadKin(__result, "NetworkKey");
        GD.Print($"BBT_SMOKE Conch emitted {_endedRound} {__0} {__4} {__1.Round()} {key}");
    }

    private static void ObserveConch(ICombatState state)
    {
        if (_arena.GetValue(null) is not { } arena || ReadKin(arena, "LocalSoul") is not { } soul ||
            ReadKin(ReadKin(arena, "BulletField"), "IsSimulationActive") is not true) return;
        var inside = (Control)ReadKin(arena, "Interior");
        var water = inside.GetNodeOrNull<ColorRect>("UnderdocksWater");
        Check((water != null) == (_index == 0 || state.RunState.Act is Underdocks), "regional water escaped its act");
        if (_index != 0)
        {
            if (!_checkedRegion) GD.Print($"BBT_SMOKE Conch region {state.RunState.Act.Id} water={water != null}");
            _checkedRegion = true;
            return;
        }
        Check(water!.Size == inside.Size && water.Material is ShaderMaterial, "water not fitted to frame");
        if (_conchSolo && _endedRound == 2 && _spinner != null && ConchDrops.Count >= 6 && _conchPause <= 60)
        {
            float clock = (float)ReadSculptureField(_spinner, "_time");
            float surface = ((ShaderMaterial)water.Material).GetShaderParameter("phase").AsSingle();
            if (_conchPause == 0)
            {
                _conchClock = clock;
                _conchSurface = surface;
                Invoke(NRun.Instance!.GlobalUi.TopBar.Pause, "OnRelease");
            }
            if (_conchPause++ == 60)
            {
                Check(clock == _conchClock && surface == _conchSurface, "ink or water advanced under pause");
                if (NCapstoneContainer.Instance?.CurrentCapstoneScreen is not NCapstoneSubmenuStack stack ||
                    stack.Stack.Peek() is not NPauseMenu menu) throw new InvalidOperationException("missing pause menu");
                Invoke(menu, "OnBackOrResumeButtonPressed", menu.GetNode<NPauseMenuButton>("%ButtonContainer/Resume"));
                GD.Print("BBT_SMOKE Conch pause 60");
            }
            return;
        }
        if (!_checkedDepth)
        {
            var drag = ModType("UnderdocksWater").GetMethod("MovementFactor", Static)!;
            float At(float y)
            {
                Invoke(soul, "PlacePlayableClampCenter", new Vector2(180, y));
                return (float)drag.Invoke(null, [soul])!;
            }
            Check(At(180) is > .79f and < .81f && At(12) > .95f, "dry and submerged control speed");
            _checkedDepth = true;
        }
        var first = LocalContext.NetId == state.Players.Min(p => p.NetId);
        var center = inside.Size / 2;
        var dest = center;
        var shot = _endedRound switch
        {
            1 => ConchDrops.Count >= 21 ? "spray" : ConchDrops.Count >= 8 ? "turn" : "jump",
            2 => ConchDrops.Count > 15 ? "ink" : ConchDrops.Count > 0 ? "rebound" : SlamShot(inside),
            _ => "rage" + _charges,
        };
        if (_spinner != null)
        {
            var drips = (System.Collections.IList)ReadSculptureField(_spinner, "_drips");
            var splashes = (System.Collections.IList)ReadSculptureField(_spinner, "_splashes");
            foreach (var drip in drips)
            {
                if (ReadKin(drip!, "Jet") is true) _sawWake = true;
                else _sawDribble = true;
            }
            float time = (float)ReadSculptureField(_spinner, "_time");
            foreach (var spill in splashes)
            {
                float age = time - (float)ReadKin(spill!, "Born");
                if (age is > .10f and < .26f && (float)ReadKin(spill!, "Radius") >= 9)
                {
                    _sawSpread = true;
                    if (ConchDrops.Count >= 20) Capture("wall" + _endedRound);
                }
            }
            if (_endedRound == 2 && _charges == 1 && drips.Count >= 6 && ConchDrops.Count == 0)
                Capture("trail");
        }
        Capture(shot);
        void Capture(string name)
        {
            if (!CommandLineHelper.HasArg("bbt-conch-shots") || !inside.HasNode("SpinnerShell") || !ConchShots.Add(name)) return;
            using var image = _tree.Root.GetTexture().GetImage();
            Check(image.SavePng($"user://Conch-{name}.png") == Error.Ok, "conch screenshot");
        }
        if (_endedRound == 3 && _charges >= 1)
            dest.Y += _charges == 1 ? 72 : -62;
        if (_endedRound is 1 or 4 || (_endedRound == 2 && (ConchDrops.Count > 0 || _charges > 0 && !first)))
        {
            bool catchDrop = _endedRound switch { 1 => first, 2 => !first, _ => !first || _conchSolo };
            var heads = ConchDrops.Where(b => ReadKin(b, "Consumed") is false)
                .Select(b => (Vector2)ReadKin(b, "Position") + (Vector2)ReadKin(b, "HitboxSize") / 2).ToArray();
            dest = new Vector2(inside.Size.X - 32, inside.Size.Y - 32);
            if (heads.Any(p => p.DistanceTo(dest) < 55)) dest.Y = 25;
            if (catchDrop && !_touchedOil && heads.FirstOrDefault(p => p.Y > 108 && p.X > 144 && p.X < 345) is var at &&
                at != Vector2.Zero)
            {
                dest = at;
                _touchedOil = true;
            }
        }
        Invoke(soul, "PlacePlayableClampCenter", dest);
    }

    private static string SlamShot(Control inside)
    {
        if (_spinner == null)
            return inside.GetNodeOrNull<Node2D>("SpinnerShell")?.Modulate.R > 4 ? "flash" : "ready";
        var actor = ReadSculptureField(_spinner, "_actor");
        var x = ((Vector2)ReadKin(actor, "Center")).X;
        return x < 45 ? "impact" : x < 245 ? "cross" : "dash";
    }

    private static void CheckConchTurn(ICombatState state)
    {
        var monster = state.Enemies.Single().Monster!;
        int last = _endedRound - 1;
        Check(_phases == last && _phases <= 4, "extra spinner phase");
        if (last == 0) Check(monster.NextMove.Id == Sequence[1], "wrong opener");
        else
        {
            // SetMoveImmediate below forces a test attack without changing the
            // RNG log used by CannotRepeat. Compare two actual rolls.
            var history = monster.MoveStateMachine!.StateLog;
            Check(history.Count >= 2 && history[^1].Id == monster.NextMove.Id && history[^2].Id != history[^1].Id,
                "repeated native spinner roll");
            GD.Print($"BBT_SMOKE Conch rolled {history[^2].Id} -> {history[^1].Id}");
            Check(_checkedDepth && _charges == (last == 2 ? 1 : last == 3 ? 3 : 0) &&
                ConchDrops.Count == (last == 3 ? 0 : 22), "wrong splash or dash count");
            Check(NCombatRoom.Instance!.GetCreatureNode(monster.Creature)!.Visuals.GetCurrentBody()!.Visible,
                "spinner stayed hidden");
            Check(monster.Creature.GetPowerAmount<StrengthPower>() == (last >= 3 ? 3 : 0), "wrong Rage timing");
            if (last == 4)
            {
                Check(_sawWake && _sawSpread && _sawDribble, "missing oil trail, wall spread or idle drip");
                GD.Print("BBT_SMOKE Conch idle, charge trail and wall splashes passed");
            }
        }
        foreach (var player in state.Players)
        {
            int hp = player.Creature.CurrentHp;
            if (last > 0)
            {
                bool first = player.NetId == state.Players.Min(p => p.NetId);
                int loss = ConchHp[player.NetId] - hp;
                int weak = player.Creature.GetPowerAmount<WeakPower>();
                GD.Print($"BBT_SMOKE Conch result {last} player={player.NetId} damage={loss} weak={weak}");
                bool oiled = (last == 1 && first) || (last == 4 && (!first || _conchSolo));
                Check(weak == (oiled ? 1 : 0), "oil Weak did not match contact");
                Check(last switch { 1 => loss == 0, 2 => loss == 11, 3 => loss is 6 or 12 or 18,
                    _ => loss == (oiled ? 11 : 0) }, "unexpected spinner damage");
            }
            ConchHp[player.NetId] = hp;
        }
        // Check the native roll above, then force coverage of both random branches.
        if (_endedRound < Sequence.Length && monster.NextMove.Id != Sequence[_endedRound])
            monster.SetMoveImmediate((MoveState)monster.MoveStateMachine!.States[Sequence[_endedRound]], true);
        _charges = 0;
        _spinner = null;
        _touchedOil = false;
        ConchDrops.Clear();
    }

    // The interactive shortcut only enters the natural encounter in a fresh
    // Underdocks run. It never installs the test driver or overrides an intent.
    private static void WaitForConch()
    {
        if (NGame.Instance?.MainMenu is not { } menu || !menu.IsNodeReady() ||
            ++_conchStartup < 30 || NAssetLoader.Instance.IsProcessing()) return;
        _tree.ProcessFrame -= WaitForConch;
        _ = StartConchTrial();
    }

    private static async Task StartConchTrial()
    {
        try
        {
            var player = await EnterConch();
            var enemy = CombatManager.Instance!.DebugOnlyGetState()!.Enemies.Single();
            Check(enemy.Monster!.NextMove.Id == Sequence[1] && player.PlayerCombatState!.TurnNumber == 1,
                "wrong initial turn");
            GD.Print($"CONCH_READY turn=1 hp={player.Creature.CurrentHp} next={enemy.Monster.NextMove.Id}");
            if (CommandLineHelper.HasArg("bbt-conch-check")) _tree.Quit();
        }
        catch (Exception error)
        {
            GD.PushError("Conch trial failed " + error);
            if (CommandLineHelper.HasArg("bbt-conch-check")) _tree.Quit(1);
        }
    }

    private static async Task<Player> EnterConch()
    {
        var game = NGame.Instance!;
        var manager = RunManager.Instance;
        Check(!SaveManager.Instance.HasRunSave && !manager.IsInProgress, "not a fresh test profile");
        SaveManager.Instance.MarkFtueAsComplete("combat_rules_ftue");
        SaveManager.Instance.MarkFtueAsComplete("shuffle_ftue");
        var player = Player.CreateForNewRun<Ironclad>(UnlockState.all, NetSingleplayerGameService.defaultNetId);
        var acts = ModelDb.ActsByIndex.Select(a => a.First(x => x.IsDefault)).ToArray();
        acts[0] = ModelDb.Act<Underdocks>();
        game.ReactionContainer.InitializeNetworking(new NetSingleplayerGameService());
        await game.StartNewSingleplayerRun(player, true, acts, [], "CONCH", GameMode.Standard, false);
        var combat = CombatManager.Instance!;
        NMapScreen.Instance?.Close(false);
        var encounter = ModelDb.Encounter<SludgeSpinnerWeak>().ToMutable();
        encounter.DebugSetRng(20261229);
        await manager.EnterRoomDebug(RoomType.Monster, model: encounter);
        await Until(() => combat.IsInProgress && !combat.PlayerActionsDisabled && player.PlayerCombatState != null,
            "no spinner fight");
        return player;
    }

    private static async Task ConchSolo()
    {
        var player = await EnterConch();
        var combat = CombatManager.Instance!;
        var manager = RunManager.Instance;
        var state = combat.DebugOnlyGetState()!;
        await PrepareHealth(state, false);
        for (_endedRound = 1; _endedRound <= 5; _endedRound++)
        {
            CheckConchTurn(state);
            if (_endedRound == 5) break;
            manager.ActionQueueSynchronizer.RequestEnqueue(new EndPlayerTurnAction(player, _endedRound));
            await Until(() =>
            {
                bool active = (bool)_active.GetValue(null)!;
                if (!_wasActive && active) _phases++;
                _wasActive = active;
                if (active) ObserveConch(state);
                return !active && !combat.PlayerActionsDisabled && player.PlayerCombatState!.TurnNumber > _endedRound;
            }, "spinner turn did not finish");
        }
        Check(_conchPause > 60, "pause was not exercised");
        GD.Print("BBT_SMOKE Conch solo passed");
    }
}
