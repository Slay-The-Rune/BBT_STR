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
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Managers;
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

    private static bool _retryArmed;

    private static string? _cachedFloorStartSaveJson;

    internal static bool IsFinalizingVanillaLoss => _finalizingVanillaLoss;

    internal static bool IsRetryArmed => _retryArmed;

    internal static bool IsRetryInProgress => _retryInProgress;

    internal static void ArmFloorRetry()
    {
        if (!IsRetrySupported() || _retryArmed)
            return;

        CaptureFloorStartSaveSnapshot();
        _retryArmed = true;
        MainFile.Logger.Info("DanmakuDeathGraceController: floor retry armed");
    }

    internal static bool IsRetrySupported()
    {
        var runManager = RunManager.Instance;
        return runManager is { IsInProgress: true }
            && runManager.NetService.Type == NetGameType.Singleplayer;
    }

    internal static async Task ConfirmRetryAsync()
    {
        if (_retryInProgress || _finalizingVanillaLoss)
            return;

        if (!IsRetrySupported())
        {
            MainFile.Logger.Warn("DanmakuDeathGraceController: retry unsupported, falling back to give up");
            await ConfirmGiveUpAsync();
            return;
        }

        var serializableRun = LoadFloorStartSaveSnapshot();
        if (serializableRun == null || NGame.Instance == null)
        {
            MainFile.Logger.Warn("DanmakuDeathGraceController: floor snapshot missing, falling back to give up");
            await ConfirmGiveUpAsync();
            return;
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

            RestoreFloorStartSaveToDisk();
            ClearRetryState(keepDiskRestore: true);

            NRun.Instance?.RunMusicController.StopMusic();
            RunManager.Instance.CleanUp(graceful: true);
            NGame.Instance.ReactionContainer.InitializeNetworking(new NetSingleplayerGameService());

            var runState = RunState.FromSerializable(serializableRun);
            await SetUpSavedSinglePlayerCompat(runState, serializableRun);
            await NGame.Instance.LoadRun(runState, serializableRun.PreFinishedRoom);
            await NGame.Instance.Transition.FadeIn(
                0.8f,
                "res://materials/transitions/fade_transition_mat.tres",
                null);
            DanmakuDeathPresentationHost.ReleaseWhiteCover();

            DanmakuDeathSource.Clear();
            StrAchievementTracker.NotifyRetried();
            MainFile.Logger.Info("DanmakuDeathGraceController: retry returned to floor start");
        }
        finally
        {
            _retryInProgress = false;
            _cachedFloorStartSaveJson = null;
            _retryArmed = false;
        }
    }

    internal static async Task ConfirmGiveUpAsync()
    {
        var combatManager = CombatManager.Instance;
        if (combatManager != null)
            await combatManager.CheckWinCondition();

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
            ClearRetryState(keepDiskRestore: false);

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

            var serializableRun = runManager.OnEnded(isVictory: false);
            nRun.ShowGameOverScreen(serializableRun);
            MainFile.Logger.Info("DanmakuDeathGraceController: give up finalized to vanilla game over");
        }
        finally
        {
            _finalizingVanillaLoss = false;
        }
    }

    internal static void PrepareForMainMenuReturn()
    {
        TryRestoreFloorStartSaveToDisk();
        ClearRetryState(keepDiskRestore: true);
    }

    internal static void ClearState() => ClearRetryState(keepDiskRestore: false);

    private static void CaptureFloorStartSaveSnapshot()
    {
        var result = SaveManager.Instance.LoadRunSave();
        if (!result.Success || result.SaveData == null)
        {
            _cachedFloorStartSaveJson = null;
            MainFile.Logger.Warn("DanmakuDeathGraceController: failed to capture floor-start snapshot");
            return;
        }

        _cachedFloorStartSaveJson = JsonSerializationUtility.ToJson(result.SaveData);
    }

    private static SerializableRun? LoadFloorStartSaveSnapshot()
    {
        if (!string.IsNullOrWhiteSpace(_cachedFloorStartSaveJson))
        {
            var cached = JsonSerializationUtility.FromJson<SerializableRun>(_cachedFloorStartSaveJson);
            if (cached.Success && cached.SaveData != null)
                return cached.SaveData;

            MainFile.Logger.Warn("DanmakuDeathGraceController: cached floor snapshot invalid, reloading current_run.save");
        }

        var result = SaveManager.Instance.LoadRunSave();
        return result.Success ? result.SaveData : null;
    }

    private static void TryRestoreFloorStartSaveToDisk()
    {
        try
        {
            RestoreFloorStartSaveToDisk();
        }
        catch (Exception ex)
        {
            MainFile.Logger.Error($"DanmakuDeathGraceController: failed to restore current_run.save: {ex}");
        }
    }

    private static void RestoreFloorStartSaveToDisk()
    {
        if (!_retryArmed || string.IsNullOrWhiteSpace(_cachedFloorStartSaveJson))
            return;

        var runSavePath = RunSaveManager.GetRunSavePath(SaveManager.Instance.CurrentProfileId, "current_run.save");
        var fileIo = new GodotFileIo(UserDataPathProvider.GetAccountScopedBasePath(null, null, null));
        fileIo.WriteFile(runSavePath, _cachedFloorStartSaveJson);
        MainFile.Logger.Info("DanmakuDeathGraceController: restored current_run.save to floor-start snapshot");
    }

    private static void ClearRetryState(bool keepDiskRestore)
    {
        _retryArmed = false;
        if (!keepDiskRestore)
            _cachedFloorStartSaveJson = null;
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
