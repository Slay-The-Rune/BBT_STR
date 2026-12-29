using System.Reflection;
using BBT_STR.Achievements;
using Godot;
using MegaCrit.Sts2.Core.Audio.Debug;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.TestSupport;

namespace BBT_STR.Combat;

/// <summary>
/// 弹幕战死亡决策结算：「再战」楼层回滚；「放弃」接原版 Game Over。
/// </summary>
internal static class DanmakuDeathGraceController
{
    private const float RetryWhiteFadeSeconds = 0.5f;

    private static bool _finalizingVanillaLoss;

    private static bool _retryInProgress;

    // LoadRunSave also associates extension data with this exact object. A plain
    // JSON round trip would silently lose it on retry.
    private static SerializableRun? _floorStart;
    private static RunState? _floorOwner;

    internal static bool IsFinalizingVanillaLoss => _finalizingVanillaLoss;

    internal static bool IsRetryInProgress => _retryInProgress;

    internal static void ArmSoloRetry()
    {
        if (!IsSoloRetrySupported() || RunManager.Instance.DebugOnlyGetState() is not { } state
            || ReferenceEquals(_floorOwner, state))
            return;

        _floorOwner = state;
        _floorStart = ReadSnapshot(state);
        if (_floorStart != null)
            MainFile.Logger.Info("DanmakuDeathGraceController: floor retry armed");
    }

    private static SerializableRun? ReadSnapshot(RunState state)
    {
        try
        {
            var result = SaveManager.Instance.LoadRunSave();
            if (result.Success && result.SaveData is { } save
                && save.SerializableRng.Seed == state.Rng.StringSeed && save.CurrentActIndex == state.CurrentActIndex
                && save.VisitedMapCoords.SequenceEqual(state.VisitedMapCoords))
                return save;
            MainFile.Logger.Warn("DanmakuDeathGraceController: no matching floor-start snapshot");
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"DanmakuDeathGraceController: failed to read floor start: {ex.Message}");
        }
        return null;
    }

    private static bool IsSoloRetrySupported()
    {
        var runManager = RunManager.Instance;
        return runManager is { IsInProgress: true, HasRunEnded: false, ShouldSave: true }
            && runManager.NetService.Type == NetGameType.Singleplayer;
    }

    internal static async Task ConfirmRetryAsync()
    {
        if (_retryInProgress || _finalizingVanillaLoss)
            return;

        var manager = RunManager.Instance;
        if (manager.DebugOnlyGetState() is not { } state || manager.HasRunEnded || NGame.Instance == null)
            return;

        var multiplayer = DanmakuDeathDecisionVoteSync.Retry;
        SerializableRun? serializableRun;
        if (manager.NetService.Type.IsMultiplayer())
        {
            if (multiplayer == null || !manager.NetService.IsConnected)
            {
                MainFile.Logger.Warn("Multiplayer retry interrupted before loading the floor");
                await NGame.Instance.ReturnToMainMenu();
                return;
            }
            serializableRun = multiplayer.Save;
        }
        else
        {
            serializableRun = IsSoloRetrySupported() && ReferenceEquals(state, _floorOwner)
                ? _floorStart ?? ReadSnapshot(state) : null;
            if (serializableRun == null)
            {
                MainFile.Logger.Warn("DanmakuDeathGraceController: solo floor snapshot missing, falling back to give up");
                await ConfirmGiveUpAsync();
                return;
            }
        }

        _retryInProgress = true;
        try
        {
            DanmakuDeathDecisionPopup.Dismiss();
            DanmakuDefeatMusic.Stop();
            await DanmakuDeathPresentationHost.PlayWhiteFadeAsync(RetryWhiteFadeSeconds);
            DanmakuDeathPresentationHost.PromoteWhiteCoverToGame();

            DanmakuDeathPresentationGate.EndBlocking();
            DanmakuDeathPresentationHost.HideBlackScreen();

            var combatManager = CombatManager.Instance;
            if (combatManager != null)
                await combatManager.CheckWinCondition();

            if (!ReferenceEquals(state, manager.DebugOnlyGetState()))
                return;
            ClearState();

            NRun.Instance?.RunMusicController.StopMusic();
            RunState runState;
            if (multiplayer != null)
            {
                await multiplayer.SetUpAsync(manager);
                runState = multiplayer.Restored;
            }
            else
            {
                manager.CleanUp(graceful: true);
                NGame.Instance.ReactionContainer.InitializeNetworking(new NetSingleplayerGameService());
                runState = RunState.FromSerializable(serializableRun);
                await SetUpSavedSinglePlayerCompat(runState, serializableRun);
            }
            await NGame.Instance.LoadRun(runState, serializableRun.PreFinishedRoom);
            await NGame.Instance.Transition.FadeIn(
                0.8f,
                "res://materials/transitions/fade_transition_mat.tres",
                null);

            DanmakuDeathSource.Clear();
            StrAchievementTracker.NotifyRetried();
            MainFile.Logger.Info("DanmakuDeathGraceController: retry returned to floor start");
        }
        catch (Exception error) when (multiplayer != null)
        {
            // A failed load must leave the host's save available for normal resumption.
            MainFile.Logger.Error($"Multiplayer retry failed: {error}");
            await NGame.Instance!.ReturnToMainMenu();
        }
        finally
        {
            DanmakuDeathPresentationHost.ReleaseWhiteCover();
            _retryInProgress = false;
            if (ReferenceEquals(_floorOwner, state))
                ClearState();
        }
    }

    internal static async Task ConfirmGiveUpAsync()
    {
        var state = RunManager.Instance.DebugOnlyGetState();
        var combatManager = CombatManager.Instance;
        if (combatManager != null)
            await combatManager.CheckWinCondition();

        if (state != null && ReferenceEquals(state, RunManager.Instance.DebugOnlyGetState())
            && !RunManager.Instance.HasRunEnded)
            ConfirmGiveUp();
    }

    internal static void ConfirmGiveUp()
    {
        if (_finalizingVanillaLoss || _retryInProgress)
            return;

        _finalizingVanillaLoss = true;
        try
        {
            StrAchievementTracker.NotifyGaveUp();
            DanmakuDeathDecisionPopup.Dismiss();
            DanmakuDefeatMusic.Stop();
            DanmakuDeathPresentationGate.EndBlocking();
            DanmakuDeathPresentationHost.HideBlackScreen();
            DanmakuDeathPresentationHost.Detach();
            ClearState();

            var runManager = RunManager.Instance;
            var nRun = NRun.Instance;
            if (runManager is not { IsInProgress: true } || nRun == null)
            {
                MainFile.Logger.Warn("DanmakuDeathGraceController: cannot finalize give up, run not in progress");
                return;
            }

            if (TestMode.IsOff)
            {
                nRun.RunMusicController.StopMusic();
                NDebugAudioManager.Instance?.StopAll();
                NAudioManager.Instance?.PlayMusic(DanmakuVanillaAudioGate.VanillaDefeatMusicEvent);
            }

            var result = runManager.OnEnded(isVictory: false);
            nRun.ShowGameOverScreen(result);
            MainFile.Logger.Info("DanmakuDeathGraceController: give up finalized to vanilla game over");
        }
        finally
        {
            _finalizingVanillaLoss = false;
        }
    }

    // Deferred game over never deletes the save. Let the native saved-run setup
    // perform its normal write, including other mods' extension data and backups.
    internal static void ClearState()
    {
        _floorStart = null;
        _floorOwner = null;
    }

    private static async Task SetUpSavedSinglePlayerCompat(RunState runState, SerializableRun serializableRun)
    {
        var setupMethod = FindRunManagerMethod("SetUpSavedSinglePlayer", "SetUpSavedSingleplayer");
        if (setupMethod == null)
            throw new MissingMethodException(typeof(RunManager).FullName, "SetUpSavedSinglePlayer");

        var result = setupMethod.Invoke(RunManager.Instance, [runState, serializableRun]);
        if (result is Task setupTask)
            await setupTask;
    }

    private static MethodInfo? FindRunManagerMethod(params string[] methodNames)
    {
        var parameterTypes = new[] { typeof(RunState), typeof(SerializableRun) };
        foreach (var name in methodNames)
        {
            var method = typeof(RunManager).GetMethod(
                name,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null,
                parameterTypes,
                null);
            if (method != null)
                return method;
        }

        return null;
    }
}
