using Godot;
using MegaCrit.Sts2.Core.Combat;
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
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Unlocks;

public static partial class LiveCombatProbe
{
    private static bool _knowledge, _sawHint, _shortHold, _fullHold, _sentCut;
    private static int _bookHealth, _cutsSeen;
    private static ulong _startedVote, _startedLesson;
    private static object? _lesson;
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
        }
        catch (Exception ex) { GD.PushError($"Knowledge rehearsal failed: {ex}"); }
    }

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
            if (host && x < 317) CyanKeys(Key.Right);
            else if (!host && now - _startedVote > 1700 && x > 19) CyanKeys(Key.Left);
            else CyanKeys();
            return;
        }
        if (_endedRound != 3 || !Frozen)
        {
            CyanKeys();
            return;
        }
        if (_lesson == null)
        {
            var clock = Cyan("Timer", "DanmakuTimeStopController")!;
            _lesson = clock.GetType().GetField("Lesson", Instance)!.GetValue(clock)!;
            _startedLesson = now;
            GD.Print("BBT_SMOKE Knowledge automatic stop");
        }
        var age = now - _startedLesson;
        _sawHint |= (bool)ReadKin(_lesson, "Prompt");
        _cutsSeen = Math.Max(_cutsSeen, (int)ReadKin(_lesson, "CutCount"));
        var fraction = (float)ReadKin(_lesson, "Charge");
        if (_cyanDrop && !host && fraction > .69f)
        {
            RunManager.Instance.NetService.Disconnect(NetError.Quit, now: true);
            CyanKeys();
            Check(!Frozen && !_tree.Paused && _cutsSeen == 0, "dropped reader still frozen");
            GD.Print("BBT_SMOKE Knowledge guest released mid-aim");
            Finish();
            return;
        }
        if (!_sawHint || _sentCut)
        {
            CyanKeys();
            return;
        }
        if (!_shortHold && fraction < .33f)
        {
            CyanKeys(Key.Z);
            return;
        }
        _shortHold = true;
        if (!_fullHold && age < (host ? 3100u : 5600u))
        {
            Check(_cutsSeen == 0, "a short tap cut the hands");
            CyanKeys();
            return;
        }
        _fullHold = true;
        if (fraction < 1) CyanKeys(Key.Z);
        else
        {
            _sentCut = true;
            CyanKeys();
            GD.Print($"BBT_SMOKE Knowledge release after {age} ms");
        }
    }

    private static void CheckKnowledgeTurn(ICombatState state)
    {
        CyanKeys();
        var boss = state.Enemies.Single(m => m.Monster is KnowledgeDemon);
        var demon = (KnowledgeDemon)boss.Monster!;
        var first = state.Players.Single(p => p.NetId == 1).Creature;
        var second = state.Players.Single(p => p.NetId == 1000).Creature;
        Check(_phases == Math.Min(3, _endedRound - 1) && !Frozen && !_tree.Paused && Cuts == null, "phase or timer leaked");
        switch (_endedRound)
        {
            case 2:
                Check(first.GetPowerAmount<MindRotPower>() == 1 && first.GetPowerAmount<DisintegrationPower>() == 0 &&
                      second.GetPowerAmount<DisintegrationPower>() == 6 && second.GetPowerAmount<MindRotPower>() == 0,
                      "the readers did not keep separate, one-time choices");
                break;
            case 3:
                Check(demon.NextMove.Intents is [UnknownIntent], "the lesson advertised a damaging attack");
                _bookHealth = first.CurrentHp;
                break;
            case 4:
                Check(_sawHint && _shortHold && _fullHold && _sentCut && _cutsSeen == 2 && _lesson != null &&
                    (bool)ReadKin(_lesson, "Completed"), "no hint, retry or double cut");
                Check(demon.IsBurnt && demon.NextMove.Id == "PONDER_MOVE" && _bookHealth == first.CurrentHp,
                    "lesson hurt the host or did not return to Ponder");
                if (_cyanDrop) GD.Print("BBT_SMOKE Knowledge host cleared wave after disconnect");
                GD.Print($"BBT_SMOKE Knowledge result cuts={_cutsSeen} damage={_bookHealth - first.CurrentHp}");
                break;
            case 5:
                Check(!demon.IsBurnt && boss.GetPowerAmount<StrengthPower>() == 2 &&
                      demon.NextMove.Id == "CURSE_OF_KNOWLEDGE_MOVE", "missing ponder actions or next curse");
                var move = demon.MoveStateMachine!.States["KNOWLEDGE_OVERWHELMING_MOVE"];
                Check(move is MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine.MoveState { Intents: [MultiAttackIntent { Repeats: 3 }] },
                    "original second-cycle intent was not restored");
                break;
        }
    }
}
