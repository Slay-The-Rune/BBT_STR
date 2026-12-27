using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.ValueProps;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Unlocks;

public static partial class LiveCombatProbe
{
    private static bool _knowledge, _sawHint, _pressed, _cancelled, _sentCut, _lastAim, _fatalPress, _fatalVerse;
    private static int _bookHealth, _otherHealth, _cutsSeen;
    private static ulong _startedVote, _startedLesson;
    private static object? _lesson;
    private static bool _sawStamp;
    private static object? _chantStage, _fireStage;
    private static int _hpBeforeMend, _beforeFire, _handCount;
    private static bool _sawTilt;
    private static int _idleFrames;

    // Optional entry for a manual playtest in the standalone, isolated test
    // installation. Stop driving the game entirely once the menu is ready.
    private static void WaitForReading()
    {
        if (NGame.Instance?.MainMenu is not { } menu || !menu.IsNodeReady() ||
            ++_idleFrames < 30 || NAssetLoader.Instance.IsProcessing()) return;
        _tree.ProcessFrame -= WaitForReading;
        _ = EnterReading();
    }

    private static async Task EnterReading()
    {
        try
        {
            var saves = SaveManager.Instance;
            Check(!saves.HasRunSave && !RunManager.Instance.IsInProgress, "use a fresh test profile");
            saves.MarkFtueAsComplete("combat_rules_ftue");
            saves.MarkFtueAsComplete("shuffle_ftue");
            var player = Player.CreateForNewRun<Ironclad>(UnlockState.all, NetSingleplayerGameService.defaultNetId);
            var acts = ModelDb.ActsByIndex.Select(a => a.First(x => x.IsDefault)).ToArray();
            acts[1] = ModelDb.Act<MegaCrit.Sts2.Core.Models.Acts.Hive>();
            var game = NGame.Instance!;
            game.ReactionContainer.InitializeNetworking(new NetSingleplayerGameService());
            await game.StartNewSingleplayerRun(player, false, acts, [], "PATIENCE", GameMode.Standard, false);
            await RunManager.Instance.EnterAct(1, false);
            MegaCrit.Sts2.Core.Nodes.Screens.Map.NMapScreen.Instance?.Close(false);
            var enemy = ModelDb.Encounter<KnowledgeDemonBoss>().ToMutable();
            enemy.DebugSetRng(20261121);
            await RunManager.Instance.EnterRoomDebug(RoomType.Boss, model: enemy);
            GD.Print("BBT_SMOKE Knowledge manual ready");
            if (CommandLineHelper.HasArg("bbt-listen"))
            {
                _mod = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "BBT_STR");
                _arena = ModType("DanmakuArenaHost").GetProperty("Arena", Static)!;
                _tree.ProcessFrame += ListenToTransition;
            }
        }
        catch (Exception ex) { GD.PushError($"Knowledge rehearsal failed: {ex}"); }
    }

    // Real-time audition in a disposable single-player run. Use the actual
    // music event and ordinary keys. Hand control back at the cyan freeze.
    private static void ListenToTransition()
    {
        try
        {
            var manager = RunManager.Instance;
            var combat = CombatManager.Instance;
            if (Frozen || !manager.IsInProgress || !combat.IsInProgress ||
                manager.DebugOnlyGetState() is not { } run || LocalContext.GetMe(run) is not { } player ||
                player.Creature.IsDead || player.PlayerCombatState == null)
            {
                CyanKeys();
                _tree.ProcessFrame -= ListenToTransition;
                GD.Print(Frozen ? "BBT_SMOKE Knowledge audition reached grip" : "BBT_SMOKE Knowledge audition ended");
                return;
            }
            if (manager.IsPaused || _tree.Paused)
            {
                CyanKeys();
                return;
            }
            if (GetBulletField() is { } field && ReadKin(field, "IsSimulationActive") is true)
            {
                if (_endedRound == 1 && CurrentStage(field) is { } stage && ReadKin(stage, "Waiting") is true) CyanKeys(Key.Right);
                else if (_endedRound == 3) DriveSutra(true, field, audition: true);
                else CyanKeys();
                return;
            }
            CyanKeys();
            int round = player.PlayerCombatState.TurnNumber;
            if (round <= _endedRound || round > 3 || combat.PlayerActionsDisabled ||
                manager.ActionQueueSynchronizer.CombatState != ActionSynchronizerCombatState.PlayPhase) return;
            _endedRound = round;
            manager.ActionQueueSynchronizer.RequestEnqueue(new EndPlayerTurnAction(player, round));
        }
        catch (Exception ex)
        {
            _tree.ProcessFrame -= ListenToTransition;
            CyanKeys();
            GD.PushError($"Knowledge audition failed: {ex}");
        }
    }

    private static async Task PreparePressure(ICombatState state)
    {
        if (_fatalPress)
        {
            await CreatureCmd.SetMaxHp(state.Players.Single(p => p.NetId == 1000).Creature, _fatalVerse ? 40 : 60);
            return;
        }
        // Make room for all six real heals on both clients.
        if (!_cyanDrop)
            await CreatureCmd.Damage(new ThrowingPlayerChoiceContext(),
                state.Enemies.Single(m => m.Monster is KnowledgeDemon), 80,
                ValueProp.Unpowered, state.Players.Single(p => p.NetId == 1).Creature, null, null);
    }

    private static object ReadFireField(object stage, string field) =>
        stage.GetType().GetField(field, Instance)!.GetValue(stage)!;

    private static void ObserveKnowledge(bool host)
    {
        if (GetBulletField() is not { } field || ReadKin(field, "IsSimulationActive") is not true)
        {
            CyanKeys();
            return;
        }
        ulong now = Time.GetTicksMsec();
        if (_endedRound == 1)
        {
            if (_startedVote == 0) _startedVote = now;
            float x = SoulPoint().X;
            if (host && x < 484) CyanKeys(Key.Right);
            else if (!host && now - _startedVote > 1700 && x > 154) CyanKeys(Key.Left);
            else CyanKeys();
            return;
        }
        if (_endedRound == 4)
        {
            _fireStage ??= CurrentStage(field);
            if (_fireStage is not { } stage) return;
            var t = (float)ReadFireField(stage, "_wildfireTime");
            var point = (Vector2)ReadKin(stage, "P") - (Vector2)ReadKin(stage, "Mid");
            var hands = (int)ReadFireField(stage, "_healedHands");
            if (hands > _handCount)
            {
                _handCount = hands;
                GD.Print($"BBT_SMOKE Knowledge repair {hands} time={t:F3}");
            }
            _sawTilt |= Math.Abs((float)ReadFireField(stage, "_wildAngle")) > .26f;
            // Host stays still to prove that many burning letters resolve one hit.
            // Guest follows a route in frame coordinates despite the tilt.
            if (host) CyanKeys();
            else CyanKeys(WildfireRoute.Steer(t, point));
            return;
        }
        if (_endedRound != 3 || !Frozen)
        {
            if (_endedRound == 3 && _startedLesson == 0) DriveSutra(host, field);
            else CyanKeys();
            return;
        }
        if (_lesson == null)
        {
            var clock = Cyan("Timer", "DanmakuTimeStopController")!;
            _lesson = clock.GetType().GetField("Lesson", Instance)!.GetValue(clock)!;
            _startedLesson = now;
            GD.Print("BBT_SMOKE Knowledge automatic stop");
        }
        if (_fatalPress && !host)
        {
            CyanKeys();
            return;
        }
        var age = now - _startedLesson;
        _sawHint |= (bool)ReadKin(_lesson, "Prompt");
        _cutsSeen = Math.Max(_cutsSeen, (int)ReadKin(_lesson, "CutCount"));
        var aiming = (bool)ReadKin(_lesson, "Aiming");
        if (_sawHint) CheckGrasp(_cutsSeen == 0);
        if (_cyanDrop && !host && aiming)
        {
            RunManager.Instance.NetService.Disconnect(NetError.Quit, now: true);
            CyanKeys();
            Check(!Frozen && !_tree.Paused && _cutsSeen == 0, "dropped reader still frozen");
            // Do not feed the probe's artificial latency queue into an already disconnected transport.
            _tree.ProcessFrame -= DeliverKin;
            KinQueue.Clear();
            GD.Print("BBT_SMOKE Knowledge guest released mid-aim");
            Finish();
            return;
        }
        if (!_sawHint || _sentCut)
        {
            CyanKeys();
            return;
        }
        if (!_cancelled)
        {
            if (aiming)
            {
                _pressed = true;
                CyanKeys(Key.Z, Key.X);
            }
            else if (!_pressed) CyanKeys(Key.Z, Key.Left);
            else
            {
                Check(_cutsSeen == 0, "cancel fired a cut");
                _cancelled = true;
                CyanKeys();
            }
            return;
        }
        if (age < (host ? 3400u : 5500u)) return;
        if (!_lastAim)
        {
            CyanKeys(Key.Z, Key.Up, Key.Right);
            if (aiming && (Vector2)ReadKin(_lesson, "Direction") == new Vector2(1,-1).Normalized()) _lastAim = true;
        }
        else
        {
            _sentCut = true;
            CyanKeys();
            GD.Print($"BBT_SMOKE Knowledge release after {age} ms");
        }
    }

    private static void CheckGrasp(bool locked)
    {
        var hand = NCombatRoom.Instance?.GetNodeOrNull<Sprite2D>("ReachingHand");
        var edge = hand?.GetNodeOrNull<Sprite2D>("CyanContour");
        Check(hand != null && edge != null && hand.IsVisibleInTree() &&
            hand.Frame == hand.Hframes * hand.Vframes - 1 &&
            edge.IsVisibleInTree() == locked && edge.Texture == hand.Texture &&
            edge.Frame == hand.Frame && edge.Offset == hand.Offset &&
            edge.GlobalTransform == hand.GlobalTransform,
            "cyan contour did not follow the frozen hand and release with the cut");
    }

    private static object? CurrentStage(object field)
    {
        if (field.GetType().GetField("_attacker", Instance)!.GetValue(field) is not KnowledgeDemon boss) return null;
        var type = _mod.GetType("BBT_STR.Patches.KnowledgeOpening", true)!;
        var opening = type.GetMethod("For", Static)!.Invoke(null, [boss]);
        return opening == null ? null : type.GetField("Current", Instance)!.GetValue(opening);
    }

    private static void DriveSutra(bool host, object field, bool audition = false)
    {
        _chantStage ??= CurrentStage(field);
        if (_chantStage is not { } stage) { CyanKeys(); return; }
        var prayer = stage.GetType().GetField("_prayer", Instance)!.GetValue(stage);
        if (prayer == null)
        {
            if (audition) CyanKeys();
            else CyanKeys(host ? Key.Up : Key.Down);
            return;
        }

        float t = (float)ReadKin(prayer, "Time");
        var local = (Vector2)ReadKin(stage, "P") - (Vector2)ReadKin(stage, "Mid");
        // The imprint stays where the wave began. Only the guest stands still for the nib.
        if (!audition && !_sawStamp && t >= SutraRoute.First + .41f)
        {
            var first = (Vector2)prayer.GetType().GetMethod("Spot", Instance)!.Invoke(prayer, [0])!;
            var count = (int)ReadKin(prayer, "Drawn");
            Check(first.Length() < 1 && count == 9 && (host ? local.Length() > 25 : local.Length() < 6),
                "the first imprint moved, lost letters or the readers did not separate");
            GD.Print($"BBT_SMOKE Knowledge imprint={first} letters={count} reader={local}");
            _sawStamp = true;
        }
        if (t >= SutraRoute.Clear && audition) CyanKeys();
        else if (t >= SutraRoute.Clear) CyanKeys(host ? Key.Up : Key.Down);
        else CyanKeys(SutraRoute.Steer(t, local, !host));
    }

    private static void CheckKnowledgeTurn(ICombatState state)
    {
        CyanKeys();
        var boss = state.Enemies.Single(m => m.Monster is KnowledgeDemon);
        var demon = (KnowledgeDemon)boss.Monster!;
        var first = state.Players.Single(p => p.NetId == 1).Creature;
        var second = state.Players.Single(p => p.NetId == 1000).Creature;
        Check(_phases == Math.Min(4, _endedRound - 1) && !Frozen && !_tree.Paused && Cuts == null, "phase or timer leaked");
        if (_endedRound is >= 2 and <= 5)
        {
            var capacity = ModType("DanmakuTensionPoints").GetMethod("Capacity", Static)!;
            int Limit(ulong player) => (int)capacity.Invoke(null, [player])!;
            Check(Limit(1) == 85 && Limit(1000) == 100, "Mind Rot capacity was lost or applied to another player");
            if (_endedRound == 2) GD.Print($"BBT_SMOKE Knowledge TP host={Limit(1)} guest={Limit(1000)}");
        }
        switch (_endedRound)
        {
            case 2:
                Check(first.GetPowerAmount<MindRotPower>() == 1 && first.GetPowerAmount<DisintegrationPower>() == 0 &&
                      second.GetPowerAmount<DisintegrationPower>() == 6 && second.GetPowerAmount<MindRotPower>() == 0,
                      "the readers did not keep separate, one-time choices");
                break;
            case 3:
                Check(demon.NextMove.Intents is [SingleAttackIntent attack] && attack.DamageCalc?.Invoke() == 22,
                    "expected one per-contact intent");
                _bookHealth = first.CurrentHp;
                _otherHealth = second.CurrentHp;
                break;
            case 4:
                Check(_sawStamp, "the first splash was not sampled");
                _hpBeforeMend = boss.CurrentHp;
                _beforeFire = first.CurrentHp;
                Check(demon.NextMove.Intents is [SingleAttackIntent fire, HealIntent, BuffIntent] &&
                    fire.DamageCalc?.Invoke() == 11, "expected attack, heal and buff on the burnt boss");
                Check(NCombatRoom.Instance?.HasNode("ReachingHand") != true, "hand remained during Ponder");
                var active = !_fatalPress || RunManager.Instance.NetService.NetId == 1;
                if (active) Check(_sawHint && _cancelled && _lastAim && _sentCut && _cutsSeen == 1 && _lesson != null &&
                    (bool)ReadKin(_lesson, "Completed"), "no prompt, cancel or single slash");
                Check(demon.IsBurnt && demon.NextMove.Id == "PONDER_MOVE" && _bookHealth - first.CurrentHp == 22,
                    "expected only upper pressure on the host before Ponder");
                if (_fatalVerse) Check(second.IsDead && _otherHealth == 24, "expected a fatal first brush stroke");
                else if (_fatalPress) Check(second.IsDead && _otherHealth == 44, "lower pressure was not fatal");
                else if (!_cyanDrop) Check(_otherHealth - second.CurrentHp == 50,
                    "expected 6 Disintegration, one brush stroke and lower pressure");
                if (_cyanDrop) GD.Print("BBT_SMOKE Knowledge host cleared wave after disconnect");
                GD.Print($"BBT_SMOKE Knowledge result host={_bookHealth-first.CurrentHp} guest={_otherHealth-second.CurrentHp-6} fatal={second.IsDead}");
                break;
            case 5:
                Check(_fireStage != null && _sawTilt && (int)ReadFireField(_fireStage, "_healedHands") == 6 &&
                      ((int[])ReadFireField(_fireStage, "_recoveredHp")).All(x => x == 10) &&
                      boss.CurrentHp - _hpBeforeMend == 60, "six shared ten-point heals were not applied exactly once");
                var ink = ReadFireField(_fireStage!, "_wildfire");
                Check((int)ReadKin(ink, "Born") == 72 && (int)ReadKin(ink, "Ignited") == 72 &&
                    (int)ReadKin(ink, "Active") == 0 && _beforeFire - first.CurrentHp == 11,
                    "the last fire was incomplete or the host was hit more than once");
                Check(NCombatRoom.Instance?.HasNode("Kindling") != true, "wrist marks left on the room");
                GD.Print($"BBT_SMOKE Knowledge wildfire healed={boss.CurrentHp - _hpBeforeMend} damage={_beforeFire - first.CurrentHp} localHits={ReadFireField(_fireStage!, "_wildHits")}");
                Check(!demon.IsBurnt && boss.GetPowerAmount<StrengthPower>() == 2 &&
                      demon.NextMove.Id == "CURSE_OF_KNOWLEDGE_MOVE", "missing ponder actions or next curse");
                var move = demon.MoveStateMachine!.States["KNOWLEDGE_OVERWHELMING_MOVE"];
                Check(move is MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine.MoveState { Intents: [MultiAttackIntent { Repeats: 3 }] },
                    "original second-cycle intent was not restored");
                break;
        }
    }
}
