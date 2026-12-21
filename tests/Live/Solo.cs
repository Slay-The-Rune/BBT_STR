using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Unlocks;

public static partial class LiveCombatProbe
{
    private static bool _solo;
    private static Task? _soloCheck;

    private static async Task Until(Func<bool> done, string message)
    {
        for (var i = 0; i < 1800 && !done(); ++i)
            await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
        Check(done(), message);
    }

    private static async Task CheckSolo()
    {
        var game = NGame.Instance!;
        var manager = RunManager.Instance;
        var saves = SaveManager.Instance;
        Check(!saves.HasRunSave && !manager.IsInProgress && !LifecycleAttached(), "expected a fresh solo profile");
        await CheckSettings();
        saves.MarkFtueAsComplete("combat_rules_ftue");
        saves.MarkFtueAsComplete("shuffle_ftue");
        var player = Player.CreateForNewRun<Ironclad>(UnlockState.all, NetSingleplayerGameService.defaultNetId);
        var acts = ModelDb.ActsByIndex.Select(acts => acts.First(a => a.IsDefault)).ToArray();
        game.ReactionContainer.InitializeNetworking(new NetSingleplayerGameService());
        var run = await game.StartNewSingleplayerRun(player, true, acts, [], "BBTRRSOLO", GameMode.Standard, false);
        Check(LifecycleAttached() && !manager.HasRunEnded, "new solo run not attached");
        Check(ModType("DanmakuTutorialState").GetProperty("ClearedByrdonisEntry", Static)!.GetValue(null) is true,
            "profile tutorial not imported");
        await CheckPausedControls();
        var moss = _mod.GetType("BBT_STR.Events.MossRoomRunState", true)!;
        moss.GetMethod("LockEggTreePianoBgm", Static)!.Invoke(null, [run]);
        await saves.SaveRun(null);
        Check(saves.HasRunSave, "missing floor save");
        GD.Print("BBT_SMOKE solo floor saved");

        async Task<object> Die()
        {
            NMapScreen.Instance?.Close(false);
            var encounter = ModelDb.Encounter<CubexConstructNormal>().ToMutable();
            encounter.DebugSetRng(20261119);
            await manager.EnterRoomDebug(RoomType.Monster, model: encounter);
            var combat = CombatManager.Instance!;
            await Until(() => combat.IsInProgress && !combat.PlayerActionsDisabled, "no combat turn");
            await CreatureCmd.Kill(manager.DebugOnlyGetState()!.Players[0].Creature, force: true);
            await Until(() => _popup.GetValue(null) != null, "missing solo decision");
            Check(!manager.HasRunEnded && LifecycleAttached() && saves.HasRunSave, "premature loss");
            return _popup.GetValue(null)!;
        }

        var retry = await Die();
        Invoke(retry, "OnRetryPressed");
        await Until(() => manager.DebugOnlyGetState() is { } current && !ReferenceEquals(current, run)
            && current.CurrentRoom != null && LifecycleAttached()
            && ModType("DanmakuDeathGraceController").GetProperty("IsRetryInProgress", Static)!.GetValue(null) is false,
            "retry did not reload the floor");
        var loaded = manager.DebugOnlyGetState()!;
        Check(loaded.Players[0].Creature.IsAlive && !manager.HasRunEnded && saves.HasRunSave, "bad retry state");
        Check(moss.GetMethod("IsEggTreePianoBgmLocked", Static)!.Invoke(null, [loaded]) is true,
            "retry dropped the run extension");
        GD.Print("BBT_SMOKE solo restored HP, save and egg tree data");
        var giveUp = await Die();
        Invoke(giveUp, "OnGiveUpPressed");
        await Until(() => manager.HasRunEnded && !LifecycleAttached(), "give up did not settle");
        Check(!saves.HasRunSave, "loss left the current run on disk");
        var achievements = _mod.GetType("BBT_STR.Achievements.StrAchievementService", true)!;
        var progress = achievements.GetProperty("State", Static)!.GetValue(null)!;
        var unlocked = (Dictionary<string, long>)progress.GetType().GetProperty("UnlockedUnix")!.GetValue(progress)!;
        Check(unlocked.GetValueOrDefault("Undying") == 42 && new[] { "FaintCourage", "ButItRefused", "DarknessFalls" }.All(unlocked.ContainsKey)
            && progress.GetType().GetProperty("RunFingerprint")!.GetValue(progress) == null,
            "death, retry and give up should be recorded before the run is detached");
        GD.Print("BBT_SMOKE solo retry and give up passed");
    }
}
