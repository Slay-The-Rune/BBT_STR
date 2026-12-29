using System.Reflection;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Nodes.Screens.PauseMenu;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

[ModInitializer(nameof(Initialize))]
public static partial class LiveCombatProbe
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;

    private sealed record Encounter(string Name, string Id, string Monster, int LastRound,
        bool CheckReplicas = false, bool DeathVote = false);

    private static readonly Encounter Kin = new("Kin", "THE_KIN_BOSS", "KinPriest", 13);
    private static readonly Dictionary<int, ulong> KinShields = [];
    private static readonly Encounter Cubex = new("Cubex", "CUBEX_CONSTRUCT_NORMAL", "CubexConstruct", 4);
    private static readonly Encounter Beast = new("Beast", "CEREMONIAL_BEAST_BOSS", "CeremonialBeast", 7);
    // End on the player turn after the final move under test.
    private static readonly Encounter[] HiveSuite =
    [
        new("Bowlbugs", "BOWLBUGS_NORMAL", "BowlbugRock", 3),
        new("Mytes", "MYTES_NORMAL", "Myte", 4),
        new("Louse", "LOUSE_PROGENITOR_NORMAL", "LouseProgenitor", 4),
        new("Toad", "SPINY_TOAD_NORMAL", "SpinyToad", 4),
        new("Beetle", "SLUMBERING_BEETLE_NORMAL", "SlumberingBeetle", 5),
        new("ExoskeletonWeak", "EXOSKELETONS_WEAK", "Exoskeleton", 3),
        new("Exoskeleton", "EXOSKELETONS_NORMAL", "Exoskeleton", 3),
        new("Tunneler", "TUNNELER_WEAK", "Tunneler", 4),
        new("Hopper", "THIEVING_HOPPER_WEAK", "ThievingHopper", 5),
    ];

    private static readonly Encounter[] CombatSuite =
    [
        Cubex,
        new("Slimes", "SLIMES_NORMAL", "Slime", 4),
        new("Ruby", "RUBY_RAIDERS_NORMAL", "RubyRaider", 4, CheckReplicas: true),
        new("Shrinker", "SHRINKER_BEETLE_WEAK", "ShrinkerBeetle", 4, CheckReplicas: true),
        new("Flyconid", "FLYCONID_NORMAL", "Flyconid", 4, CheckReplicas: true),
        Cubex with { Name = "DeathVote", DeathVote = true },
    ];

    private static Encounter[] _suite = null!;
    private static SceneTree _tree = null!;
    private static Assembly _mod = null!;
    private static PropertyInfo _active = null!;
    private static PropertyInfo _arena = null!;
    private static PropertyInfo _awaitingVote = null!;
    private static FieldInfo _popup = null!;
    private static readonly List<double> FrameTimes = [];
    private static ICombatState? _previous;
    private static ICombatState? _observed;
    private static Task? _prepareHealth;
    private static bool _ready;
    private static bool _entered;
    private static bool _presentationChecked;
    private static bool _wasActive;
    private static bool _sawReplicas;
    private static ulong _rubyGhostId;
    private static bool _sawGroupAttack;
    private static bool _voted;
    private static bool _pause;
    private static bool _gold;
    private static Task? _goldCheck;
    private static bool _quitRequested;
    private static bool _pauseClientStarted;
    private static bool _recordingChecksums;
    private static int _index;
    private static int _phases;
    private static int _endedRound;
    private static ulong _previousFrame;

    public static void Initialize()
    {
        _tree = (SceneTree)Engine.GetMainLoop();
        if (CommandLineHelper.HasArg("bbt-read"))
        {
            _tree.ProcessFrame += WaitForReading;
            return;
        }
        _mod = AppDomain.CurrentDomain.GetAssemblies().Single(assembly => assembly.GetName().Name == "BBT_STR");
        if (CommandLineHelper.HasArg("bbt-studio"))
        {
            _tree.ProcessFrame += WaitForStudio;
            return;
        }
        _active = ModType("DanmakuPhase").GetProperty("IsActive", Static)!;
        _arena = ModType("DanmakuArenaHost").GetProperty("Arena", Static)!;
        _awaitingVote = ModType("DanmakuDeathHandler").GetProperty("IsAwaitingAllDeathDecision", Static)!;
        _popup = ModType("DanmakuDeathDecisionPopup").GetField("_activePopup", Static)!;
        _pause = CommandLineHelper.HasArg("bbt-pause");
        _gold = CommandLineHelper.HasArg("bbt-gold");
        _prophecy = CommandLineHelper.HasArg("bbt-prophecy");
        _touch = CommandLineHelper.HasArg("bbt-touch");
        _cyan = CommandLineHelper.HasArg("bbt-cyan");
        _knowledge = CommandLineHelper.HasArg("bbt-knowledge");
        _sculpture = CommandLineHelper.HasArg("bbt-sculpture");
        _byrdonis = CommandLineHelper.HasArg("bbt-byrdonis");
        _birdDrop = _byrdonis && CommandLineHelper.HasArg("bbt-byrdonis-drop");
        _fatalVerse = _knowledge && CommandLineHelper.HasArg("bbt-prelude-death");
        _fatalPress = _fatalVerse || (_knowledge && CommandLineHelper.HasArg("bbt-pressure-death"));
        _cyanDrop = CommandLineHelper.HasArg("bbt-cyan-drop");
        _cyanSolo = CommandLineHelper.HasArg("bbt-cyan-solo");
        if (_cyan || _cyanSolo) InstallCyanDummy();
        _solo = CommandLineHelper.HasArg("bbt-solo");
        _saveMode = CommandLineHelper.GetValue("bbt-save-mode");
        if (_saveMode == "receive")
            WatchRejoin();
        _suite = _gold ? [Cubex]
            : _sculpture ? [new("Sculpture", "DEVOTED_SCULPTOR_WEAK", "DevotedSculptor", 6)]
            : _byrdonis ? [new("Byrdonis", "BYRDONIS_ELITE", "Byrdonis", _birdDrop ? 2 : 6)]
            : _knowledge ? [new("Knowledge", "KNOWLEDGE_DEMON_BOSS", "KnowledgeDemon", _cyanDrop || _fatalPress ? 4 : 5, CheckReplicas: true)]
            : _cyan ? [new("Cyan", "BBT_STR_ENCOUNTER_TEST_DANMAKU_ENCOUNTER", "TestDanmakuEnemy", _cyanDrop ? 2 : 5, CheckReplicas: true)]
            : _touch ? [new("Slimes", "SLIMES_NORMAL", "Slime", 3)]
            : CommandLineHelper.HasArg("bbt-kin") ? [Kin]
            : CommandLineHelper.HasArg("bbt-hive") ? HiveSuite
            : CommandLineHelper.HasArg("bbt-beast") ? [Beast] : CombatSuite;
        if (_suite[0] == Kin) PrepareKin();
        if (_cyan || _knowledge || _byrdonis || _sculpture) PrepareKin(delayOnly: true);
        _tree.ProcessFrame += Tick;
    }

    private static void Tick()
    {
        var now = Time.GetTicksUsec();
        if (_wasActive && _previousFrame != 0)
            FrameTimes.Add((now - _previousFrame) / 1000d);
        _previousFrame = now;
        try
        {
            Step();
        }
        catch (Exception error)
        {
            GD.PushError($"BBT_SMOKE failed {error}");
            _tree.ProcessFrame -= Tick;
        }
    }

    private static void Step()
    {
        if (!_presentationChecked)
        {
            CheckPresentation();
            _presentationChecked = true;
        }

        if (_saveMode == "receive")
        {
            if (_rejoined is { } response)
            {
                Check(response.combatState != null, "rejoin response lost combat data");
                var fingerprint = Progress(RunState.FromSerializable(response.serializableRun), 29, false);
                GD.Print($"BBT_SMOKE rejoin response {fingerprint}");
                Finish();
            }
            return;
        }
        if ((_saveMode is "reload" or "recover") && !_ready)
        {
            TryReadyLoadedLobby();
            return;
        }
        if (_saveMode is "write" or "resume")
        {
            if (!File.Exists(_saveMode + "-ready"))
                return;
            _soloCheck ??= CheckSaveProcess(_saveMode);
            if (_soloCheck.IsCompleted)
            {
                _soloCheck.GetAwaiter().GetResult();
                Finish();
            }
            return;
        }

        if (_solo || _cyanSolo)
        {
            if (!File.Exists("solo-ready"))
                return;
            _soloCheck ??= _cyanSolo ? CheckSoloCyan() : CheckSolo();
            if (_soloCheck.IsCompleted)
            {
                _soloCheck.GetAwaiter().GetResult();
                Finish();
            }
            return;
        }

        if (!_ready && FindSelect(_tree.Root) is { Lobby: { Players.Count: 2 } lobby })
        {
            if (_touch && !File.Exists("touch-ready")) return;
            _ready = true;
            if (_byrdonis && CommandLineHelper.GetValue("fastmp") == "join")
            {
                // Simulate a previous lobby that ended without CombatEnded on this client.
                var session = ModType("DanmakuCelesteSession");
                session.GetMethod("EnsureTestMap", Static)!.Invoke(null, null);
                session.GetMethod("EnterRoom", Static)!.Invoke(null, ["C"]);
                GD.Print("BBT_SMOKE Byrdonis guest retained a stale C room");
            }
            if (_touch)
                CheckRuntimeServices();
            SaveManager.Instance.MarkFtueAsComplete("combat_rules_ftue");
            SaveManager.Instance.MarkFtueAsComplete("shuffle_ftue");
            lobby.SetReady(true);
            return;
        }

        if (_pause && RunManager.Instance is { IsInProgress: true, NetService.Type: NetGameType.Client })
            _pauseClientStarted = true;
        if ((_quitRequested || _pauseClientStarted) && !RunManager.Instance.IsInProgress && NGame.Instance?.MainMenu != null)
        {
            Check(!LifecycleAttached(), "network handlers still bound after save and quit");
            GD.Print(_quitRequested
                ? "BBT_SMOKE pause save and quit reached main menu"
                : "BBT_SMOKE pause guest reached main menu");
            Finish();
            return;
        }

        if (RunManager.Instance is not { IsInProgress: true } manager
            || manager.DebugOnlyGetState() is not { } run || LocalContext.GetMe(run) is not { } local)
            return;

        if (_saveMode is "seed" or "reload" or "recover")
        {
            if (run.CurrentRoom == null || manager.NetService.IsGameLoading)
                return;
            _soloCheck ??= CheckNetworkSave(manager, run, local);
            if (_soloCheck.IsCompleted)
            {
                _soloCheck.GetAwaiter().GetResult();
                Finish();
            }
            return;
        }

        if (_pause)
        {
            if (!_quitRequested && manager.NetService.Type == NetGameType.Host
                && run.CurrentRoom != null && NRun.Instance?.GlobalUi.TopBar.Pause is { } pauseButton)
            {
                _quitRequested = true;
                Invoke(pauseButton, "OnRelease");
                if (NCapstoneContainer.Instance?.CurrentCapstoneScreen is not NCapstoneSubmenuStack stack
                    || stack.Stack.Peek() is not NPauseMenu menu)
                    throw new InvalidOperationException("Pause menu did not open");
                Invoke(menu, "OnSaveAndQuitButtonPressed", menu.GetNode<NPauseMenuButton>("%ButtonContainer/SaveAndQuit"));
            }
            return;
        }

        if (!_recordingChecksums)
        {
            Check(LifecycleAttached(), "active run has no lifecycle bindings");
            _recordingChecksums = true;
            manager.ChecksumTracker.ChecksumGenerated += RecordChecksum;
        }

        if (_prophecy)
        {
            if (run.CurrentRoom == null)
                return;
            _prophecyCheck ??= CheckProphecy(manager, run, local);
            if (_prophecyCheck.IsCompleted)
            {
                _prophecyCheck.GetAwaiter().GetResult();
                Finish();
            }
            return;
        }

        var encounter = _suite[_index];
        if (_byrdonis && _birdWon)
        {
            Check(_phases == 5 && _birdRound == 5 && _birdReachedGoal, "Byrdonis won before the last room");
            Check(ModType("DanmakuCelesteSession").GetProperty("CurrentProgress", Static)!.GetValue(null) == null,
                "room progress survived victory");
            CheckBirdRewards(_observed!);
            GD.Print("BBT_SMOKE Byrdonis room cleared E");
            CompleteEncounter(encounter, _observed!);
            return;
        }
        if (!_entered && _index == 0 && run.CurrentRoom != null
            && !GuestRoomReady(manager.NetService.Type == NetGameType.Host))
            return;
        if (!_entered && run.CurrentRoom != null && manager.NetService.Type == NetGameType.Host)
        {
            _entered = true;
            manager.ActionQueueSynchronizer.RequestEnqueue(new ConsoleCmdGameAction(local,
                $"fight {encounter.Id} 20261119", inCombat: _index > 0));
            return;
        }

        if (encounter.DeathVote && HandleDeathVote())
            return;

        var combat = CombatManager.Instance;
        if (combat is not { IsInProgress: true } || combat.DebugOnlyGetState() is not { } state
            || local.PlayerCombatState == null || ReferenceEquals(state, _previous)
            || !state.Enemies.Any(enemy => enemy.Monster?.GetType().Name.Contains(encounter.Monster) == true))
            return;

        if (!ReferenceEquals(_observed, state))
        {
            if (state.CurrentSide != CombatSide.Player || combat.PlayerActionsDisabled)
                return;
            _observed = state;
            _prepareHealth = _knowledge ? PreparePressure(state) : _cyan ? PrepareCyan(run) : PrepareHealth(state, encounter.DeathVote);
        }
        if (!_prepareHealth!.IsCompleted)
            return;
        _prepareHealth.GetAwaiter().GetResult();

        if (_gold && run.CurrentRoom is CombatRoom room)
        {
            _goldCheck ??= CheckGold(state, room, manager.NetService.Type);
            if (_goldCheck.IsCompleted)
            {
                _goldCheck.GetAwaiter().GetResult();
                Finish();
            }
            return;
        }

        var active = (bool)_active.GetValue(null)!;
        if (active && !_wasActive)
        {
            ++_phases;
            GD.Print($"BBT_SMOKE {encounter.Name} phase {_phases} enemy round {state.RoundNumber}");
            if (encounter == Cubex) CheckCreatureHoverTips(duringPhase: true);
        }
        _wasActive = active;
        if (_touch && active) ObserveTouch(manager.NetService.Type == NetGameType.Host);
        if (_cyan && active) ObserveCyan(manager.NetService.Type == NetGameType.Host);
        if (_knowledge && active) ObserveKnowledge(manager.NetService.Type == NetGameType.Host);
        if (_sculpture && active) ObserveSculpture(manager.NetService.Type == NetGameType.Host);
        if (_byrdonis && active) ObserveByrdonis(manager.NetService.Type == NetGameType.Host);
        if (active && encounter == Kin && !KinShields.ContainsKey(_endedRound)
            && ModType("DanmakuGreenSoulTurn").GetProperty("SoloNetId", Static)!.GetValue(null) is ulong seat)
        {
            KinShields.Add(_endedRound, seat);
            GD.Print($"BBT_SMOKE Kin shield {_endedRound} owner {seat}");
        }
        if (active && !_sawGroupAttack && _suite == HiveSuite && _endedRound == 1
            && encounter.Name is "Bowlbugs" or "Beetle" && GetBulletField() is { } groupField
            && groupField.GetType().GetField("_simulationLeaseCount", Instance)?.GetValue(groupField) is int leases
            && leases == state.Enemies.Count)
        {
            _sawGroupAttack = true;
            GD.Print($"BBT_SMOKE {encounter.Name} simultaneous attacks {leases}");
        }
        if (active && encounter.CheckReplicas && !_sawReplicas && HasReplicas())
        {
            _sawReplicas = true;
            GD.Print($"BBT_SMOKE {encounter.Name} network replicas");
        }
        if (active && encounter.Name == "Ruby" && _rubyGhostId == 0)
            ObserveAssassinGhost(state);

        if (active || state.CurrentSide != CombatSide.Player || combat.PlayerActionsDisabled
            || local.PlayerCombatState.TurnNumber <= _endedRound)
            return;

        _endedRound = local.PlayerCombatState.TurnNumber;
        if (_touch) CheckTouchTurn(manager.NetService.Type == NetGameType.Host);
        if (_cyan) CheckCyanTurn(run);
        if (_knowledge) CheckKnowledgeTurn(state);
        if (_sculpture) CheckSculptureTurn(state);
        if (encounter == Cubex) CheckCreatureHoverTips(duringPhase: false);
        var hp = string.Join(",", state.Players.OrderBy(player => player.NetId)
            .Select(player => $"{player.NetId}:{player.Creature.CurrentHp}"));
        GD.Print($"BBT_SMOKE {encounter.Name} play {_endedRound} health {hp}");
        if (_byrdonis) CheckByrdonisTurn(state);
        if (encounter.Monster == "Exoskeleton" && _endedRound == 1)
        {
            var first = state.Enemies.Single(enemy => enemy.SlotName == "first").Monster!;
            Check(first.NextMove.Id == "SKITTER_MOVE" && first.NextMove.Intents.Single() is MultiAttackIntent,
                $"{encounter.Name} lost the original multi-hit Skitter intent");
        }
        if (_suite == HiveSuite && _endedRound == 2 && encounter.Name is "Bowlbugs" or "Beetle")
        {
            Check(_sawGroupAttack, $"{encounter.Name} headbutt suppressed a companion attack");
            var expected = encounter.Name == "Beetle" ? "STUNNED" : "HEADBUTT_MOVE";
            var rock = state.Enemies.Select(enemy => enemy.Monster)
                .OfType<MegaCrit.Sts2.Core.Models.Monsters.BowlbugRock>().Single();
            Check(rock.NextMove.Id == expected, $"{encounter.Name} expected {expected}, saw {rock.NextMove.Id}");
            GD.Print($"BBT_SMOKE {encounter.Name} rock {rock.NextMove.Id}");
        }
        if (_endedRound >= encounter.LastRound && !encounter.DeathVote)
        {
            CompleteEncounter(encounter, state);
            return;
        }
        manager.ActionQueueSynchronizer.RequestEnqueue(new EndPlayerTurnAction(local, _endedRound));
    }

    private static void CompleteEncounter(Encounter encounter, ICombatState state)
    {
        if (encounter.Monster == "Exoskeleton")
            Check(_phases == 0, $"{encounter.Name} unexpectedly opened a danmaku phase");
        else
            Check(_phases > 0, $"{encounter.Name} did not open a danmaku phase");
        if (encounter.Name == "Ruby")
        {
            Check(_rubyGhostId != 0, "seeded assassin did not produce a bound afterimage");
            Check(GodotObject.InstanceFromId(_rubyGhostId) is not Node ghost || ghost.IsQueuedForDeletion(),
                "assassin afterimage survived its move");
        }
        if (encounter == Kin)
        {
            CheckKin();
            Check(_phases == 12, $"Kin opened {_phases} phases");
            int[] expected = [1, 2, 4, 5, 6, 7, 8, 9, 10, 12];
            Check(KinShields.Keys.SequenceEqual(expected), "Kin took a seat on the transfer or a red round");
            for (var i = 0; i < expected.Length; i++)
                Check(KinShields[expected[i]] == state.Players[i % state.Players.Count].NetId,
                    $"Wrong Kin shield owner on round {expected[i]}");
        }
        if (encounter.Name == "Slimes")
            Check(_phases == _endedRound - 1, "Slimes did not share one danmaku phase per enemy turn");
        Check(!encounter.CheckReplicas || _sawReplicas, $"{encounter.Name} did not spawn network replicas");
        if (_phases > 0)
        {
            var frames = FrameTimes.Order().ToArray();
            var p95 = frames[(int)Math.Ceiling(frames.Length * 0.95) - 1];
            GD.Print(FormattableString.Invariant($"BBT_SMOKE {encounter.Name} frames {frames.Length} p95 {p95:F2} ms"));
        }
        GD.Print($"BBT_SMOKE {encounter.Name} complete");
        if (++_index == _suite.Length)
        {
            Finish();
            return;
        }
        _previous = state;
        _entered = _sawReplicas = _sawGroupAttack = _wasActive = false;
        _endedRound = _phases = 0;
        FrameTimes.Clear();
    }

    private static void CheckCreatureHoverTips(bool duringPhase)
    {
        var room = NCombatRoom.Instance!;
        var tips = (IDictionary<Control, NHoverTipSet>)typeof(NHoverTipSet)
            .GetField("_activeHoverTips", Static)!.GetValue(null)!;
        var enemy = room.CreatureNodes.First(node => node.Entity.IsEnemy);
        foreach (var node in room.CreatureNodes)
        {
            var hitbox = node.Hitbox;
            if (duringPhase)
                Check(!tips.ContainsKey(hitbox), "A pre-existing creature tip survived arena entry");
            if (node.IsFocused) hitbox.EmitSignal(Control.SignalName.MouseExited);
            hitbox.EmitSignal(Control.SignalName.MouseEntered);
            try
            {
                Check(node.IsFocused && tips.ContainsKey(hitbox) == !duringPhase, "Unexpected creature mouse hover");
                node.ShowHoverTips(node.Entity.HoverTips);
                Check(tips.ContainsKey(hitbox) == !duringPhase, "Unexpected creature tip refresh");
            }
            finally
            {
                hitbox.EmitSignal(Control.SignalName.MouseExited);
            }
        }

        // Leave the pointer over Cubex as it starts its first barrage.
        if (!duringPhase && _endedRound == 2)
            enemy.Hitbox.EmitSignal(Control.SignalName.MouseEntered);
        if (duringPhase)
        {
            var other = NHoverTipSet.CreateAndShow(room.Ui, enemy.Entity.HoverTips);
            NHoverTipSet.Remove(room.Ui);
            Check(other != null, "Non-creature hover tips were globally blocked");
        }
        GD.Print($"BBT_SMOKE Cubex creature hover round {_endedRound} suppressed={duringPhase}");
    }

    private static void ObserveAssassinGhost(ICombatState state)
    {
        var assassin = state.Enemies.FirstOrDefault(e => e.Monster is MegaCrit.Sts2.Core.Models.Monsters.AssassinRubyRaider);
        if (assassin == null || NCombatRoom.Instance?.GetCreatureNode(assassin)?.Visuals is not { } live)
            return;
        foreach (var copy in live.GetParent().GetChildren().OfType<NCreatureVisuals>())
        {
            if (copy == live || !copy.HasMeta("_bbt_killshot_ghost") || copy.IsQueuedForDeletion())
                continue;
            Check(copy.IsVisibleInTree() && copy.Body != null && copy.Body != live.Body && copy.Bounds != null
                && copy.IntentPosition != null && copy.VfxSpawnPosition != null && copy.SpineBody != null,
                "assassin afterimage is missing its own visuals or markers");
            _rubyGhostId = copy.GetInstanceId();
            GD.Print("BBT_SMOKE Ruby bound assassin afterimage");
            break;
        }
    }

    private static async Task CheckGold(ICombatState state, CombatRoom room, NetGameType type)
    {
        var model = ModelDb.AllRelics.Single(relic => relic.GetType().FullName == "BBT_STR.Relics.CdBagel");
        var owner = state.Players.Single(player => player.NetId == 1000);
        var relic = await RelicCmd.Obtain(model.ToMutable(), owner);
        // The probe grants the relic locally. A faster client must not report a payout
        // before the host has the relic and can validate its payout index.
        var host = type == NetGameType.Host;
        File.WriteAllText(host ? "bagel-host.ready" : "bagel-guest.ready", "ready");
        var peer = host ? "bagel-guest.ready" : "bagel-host.ready";
        await Until(() => File.Exists(peer), "peer did not obtain CD Bagel");
        var before = owner.Gold;
        SaveManager.Instance.SettingsSave.VolumeMaster = type == NetGameType.Client ? 0.75f : 0.2f;
        var first = relic.AfterCombatEnd(room);
        var sameRoom = relic.AfterCombatEnd(room);
        await Task.WhenAll(first, sameRoom);
        Check(owner.Gold - before == 14, $"CD Bagel awarded {owner.Gold - before} instead of 14");
        GD.Print("BBT_SMOKE CD Bagel awarded 14 once");
    }

    private static object? GetBulletField()
    {
        var arena = _arena.GetValue(null);
        return arena?.GetType().GetProperty("BulletField", Instance)?.GetValue(arena);
    }

    private static bool HasReplicas()
    {
        var field = GetBulletField();
        return field?.GetType().GetField("_networkReplicas", Instance)?.GetValue(field)
            is System.Collections.IDictionary { Count: > 0 };
    }

    private static bool LifecycleAttached() => (bool)_mod.GetType("BBT_STR.Patches.StrRunLifecycle", true)!
        .GetProperty("Attached", Static)!.GetValue(null)!;

    private static bool HandleDeathVote()
    {
        var awaiting = (bool)_awaitingVote.GetValue(null)!;
        if (_voted && !awaiting)
        {
            if (!RunManager.Instance.HasRunEnded)
                return true;
            Check(!LifecycleAttached(), "end of run retained multiplayer handlers");
            GD.Print("BBT_SMOKE all-death vote resolved");
            Finish();
            return true;
        }
        if (!_voted && awaiting && _popup.GetValue(null) is { } popup)
        {
            Check(LifecycleAttached() && !RunManager.Instance.HasRunEnded,
                "death presentation finalized the run before a decision");
            _voted = true;
            GD.Print("BBT_SMOKE all-death popup opened");
            Invoke(popup, "OnGiveUpPressed");
        }
        return awaiting;
    }

    private static async Task PrepareHealth(ICombatState state, bool deathVote)
    {
        foreach (var player in state.Players.OrderBy(player => player.NetId))
        {
            if (deathVote)
                await CreatureCmd.SetMaxHp(player.Creature, 10);
            else
                await CreatureCmd.GainMaxHp(player.Creature, 300);
            // Test both raw (Bowlbugs) and blocked (Beetle) contact without playing orbital cards.
            if (_suite == HiveSuite && _suite[_index].Name == "Beetle")
                await CreatureCmd.GainBlock(player.Creature, 20, MegaCrit.Sts2.Core.ValueProps.ValueProp.Move, null);
        }
    }

    private static void CheckPresentation()
    {
        foreach (var cue in new[] { "snd_bell_bounce_short", "snd_knight_boxbreak", "snd_wideslash_low" })
        {
            var sound = ResourceLoader.Load<AudioStreamWav>($"res://BBT_STR/audios/sounds/{cue}.wav");
            Check(sound != null && sound.GetLength() > 0, $"invalid WAV resource {cue}");
        }
        using var original = new CanvasItemMaterial();
        var root = new Node2D();
        _tree.Root.AddChild(root);
        try
        {
            var sprite = new Sprite2D { Material = original, UseParentMaterial = true, ZIndex = 3 };
            var removed = new Sprite2D();
            root.AddChild(sprite);
            root.AddChild(removed);
            var layers = Activator.CreateInstance(ModType("Patterns.DanmakuCeremonialBeastLayers"), nonPublic: true)!;
            var fog = Activator.CreateInstance(ModType("Patterns.DanmakuCeremonialBeastFog"), nonPublic: true)!;
            Invoke(layers, "Remember", sprite);
            Invoke(layers, "Remember", removed);
            sprite.ZAsRelative = false;
            sprite.ShowBehindParent = true;
            sprite.ZIndex = 12;
            Invoke(fog, "SetBlue", root, root);
            var material = sprite.Material;
            Check(material is ShaderMaterial && !sprite.UseParentMaterial, "blue fog did not take ownership");
            var newParent = new Node2D();
            root.AddChild(newParent);
            sprite.Reparent(newParent);
            removed.Free();
            Invoke(fog, "SetWhite", root, root, 0.4f);
            Check(sprite.Material == material && !(bool)fog.GetType().GetProperty("IsBlue", Instance)!.GetValue(fog)!,
                "white fog did not reuse the blue material");
            Invoke(fog, "Clear");
            Invoke(fog, "Clear");
            Invoke(layers, "Restore");
            Invoke(layers, "Restore");
            Check(sprite.Material == original && sprite.UseParentMaterial, "original material was not restored");
            Check(sprite.GetParent() == newParent && sprite.ZIndex == 3 && sprite.ZAsRelative && !sprite.ShowBehindParent,
                "reparented node did not retain its original drawing state");
            GD.Print("BBT_SMOKE Godot fog and layer restore passed");
        }
        finally
        {
            root.Free();
        }
    }

    private static Type ModType(string name) => _mod.GetType("BBT_STR.Combat." + name, throwOnError: true)!;

    private static void Invoke(object instance, string method, params object[] args) =>
        instance.GetType().GetMethod(method, Instance)!.Invoke(instance, args);

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private static void Finish()
    {
        if (RunManager.Instance.ChecksumTracker != null)
            RunManager.Instance.ChecksumTracker.ChecksumGenerated -= RecordChecksum;
        GD.Print("BBT_SMOKE complete");
        _tree.ProcessFrame -= Tick;
    }

    private static void RecordChecksum(NetChecksumData data, string context, NetFullCombatState state) =>
        GD.Print($"BBT_SMOKE checksum {data.id} {data.checksum:X8} {context}");

    private static NCharacterSelectScreen? FindSelect(Node node)
    {
        if (node is NCharacterSelectScreen { Visible: true } screen)
            return screen;
        foreach (var child in node.GetChildren())
        {
            if (FindSelect(child) is { } found)
                return found;
        }
        return null;
    }
}
