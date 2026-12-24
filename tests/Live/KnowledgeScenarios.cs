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
    private static bool _knowledge, _reading, _sawSeal, _sentCut;
    private static int _maxBroken, _bookHealth;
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
        if (_endedRound == 1)
        {
            float x = SoulPoint().X;
            if (host && x < 516) CyanKeys(Key.Right);
            else if (!host && x > 162) CyanKeys(Key.Left);
            else CyanKeys();
            return;
        }
        if (_endedRound != 3 || Cuts is not { } cuts)
        {
            // The host keeps running. Only the guest stands still and wakes the party.
            if (host && _endedRound == 3 && !Frozen) CyanKeys(Key.Right);
            else CyanKeys();
            return;
        }
        if (Frozen && !_reading)
        {
            _reading = true;
            Check((int)ReadKin(cuts, "BladeCount") == 1 && (int)ReadKin(cuts, "ChainLimit") == 5,
                "unexpected cyan limits");
        }
        if (Frozen && !host && !_sentCut && TimeLeft is > 0 and < 3.65f)
        {
            if (_cyanDrop && Chain == 5)
            {
                RunManager.Instance.NetService.Disconnect(NetError.Quit, now: true);
                CyanKeys();
                Check(!Frozen && !_tree.Paused && Chain == 0 && Cuts == null, "dropped reader still frozen");
                GD.Print("BBT_SMOKE Knowledge guest released mid-aim");
                Finish();
                return;
            }
            if (Chain == 5 && TimeLeft < .095f)
            {
                _sentCut = true;
                GD.Print(FormattableString.Invariant($"BBT_SMOKE Knowledge release {TimeLeft:F5}"));
                CyanKeys();
            }
            else CyanKeys(Key.Z, Key.Up);
        }
        else CyanKeys();
        _maxBroken = Math.Max(_maxBroken, (int)ReadKin(cuts, "Broken"));
        if (!Frozen && _maxBroken == 5)
            _sawSeal = (bool)cuts.GetType().GetMethod("CutOrdinal", Instance)!.Invoke(cuts, [1u])!;
    }

    private static void CheckKnowledgeTurn(ICombatState state)
    {
        CyanKeys();
        var boss = state.Enemies.Single(m => m.Monster is KnowledgeDemon);
        var demon = (KnowledgeDemon)boss.Monster!;
        var first = state.Players.Single(p => p.NetId == 1).Creature;
        var second = state.Players.Single(p => p.NetId == 1000).Creature;
        Check(_phases == _endedRound - 1 && !Frozen && !_tree.Paused && Cuts == null, "phase or timer leaked");
        switch (_endedRound)
        {
            case 2:
                Check(first.GetPowerAmount<MindRotPower>() == 1 && first.GetPowerAmount<DisintegrationPower>() == 0 &&
                      second.GetPowerAmount<DisintegrationPower>() == 6 && second.GetPowerAmount<MindRotPower>() == 0,
                      "the readers did not keep separate, one-time choices");
                break;
            case 3:
                Check(demon.NextMove.Intents is [SingleAttackIntent { Repeats: 1 } attack] &&
                    attack.DamageCalc?.Invoke() == 18, "expected one 18 damage overload");
                _bookHealth = first.CurrentHp;
                break;
            case 4:
                if (_cyanDrop)
                {
                    Check(_reading && demon.IsBurnt && !_sawSeal && _maxBroken == 0, "disconnected aim fired");
                    GD.Print("BBT_SMOKE Knowledge host cleared wave after disconnect");
                    break;
                }
                Check(RunManager.Instance.NetService.NetId != 1000 || _sentCut, "missed late release window");
                Check(_reading && _sawSeal && _maxBroken == 5 && demon.IsBurnt, "no shared five link seal and burnt stance");
                Check(_bookHealth - first.CurrentHp == 18, "multiple palm contacts must deal exactly one hit");
                GD.Print($"BBT_SMOKE Knowledge result sealed={_sawSeal} chain={_maxBroken} damage={_bookHealth - first.CurrentHp}");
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
