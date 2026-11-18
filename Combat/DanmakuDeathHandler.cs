using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>
/// 弹幕战内玩家死亡后触发碎裂演出，并按场景决定是否黑屏与暂停弹场。
/// </summary>
internal static class DanmakuDeathHandler
{
    internal const float PostShardDelaySeconds = 0.8f;

    private static readonly HashSet<ulong> ActivePresentations = [];

    private static bool _allDeathSessionStarted;

    private static bool _decisionApplied;

    private static Task<DanmakuDeathDecisionPopup.Choice>? _sharedDecisionTask;

    internal static bool IsAwaitingAllDeathDecision => _allDeathSessionStarted && !_decisionApplied;

    internal static void Register()
    {
        CombatManager.Instance!.CombatEnded += OnCombatEnded;
        DanmakuDeathPresentationHost.Register();
        DanmakuDefeatMusic.Register();
        DanmakuDeathDecisionVoteSync.Register();
    }

    /// <summary>弹幕战内玩家死亡（任意致死来源）。</summary>
    internal static void NotifyPlayerDeath(Creature target)
    {
        if (target.Player == null)
            return;

        BBT_STR.Achievements.StrAchievementTracker.NotifyPlayerDeath(target);

        var netId = target.Player.NetId;
        if (!ActivePresentations.Add(netId))
            return;

        var mode = ResolvePresentationMode();

        #region agent log
        DanmakuSyncDebugLog.Write(
            "DanmakuDeathHandler.cs:NotifyPlayerDeath",
            "player death presentation scheduled",
            new
            {
                playerNetId = netId,
                mode = mode.ToString(),
                alivePlayers = CombatManager.Instance?.DebugOnlyGetState()?.Players.Count(p => p.Creature is { IsDead: false }),
                netRole = RunManager.Instance?.NetService.Type.ToString(),
            },
            "G");
        #endregion

        if (mode == DanmakuSoulDeathAnimation.PresentationMode.FullWithBlackScreen)
        {
            BeginAllDeathSessionOnce();
            DanmakuDeathPresentationHost.EnsureAttached();
            DanmakuDeathPresentationHost.ShowBlackScreen();
        }

        TaskHelper.RunSafely(RunPresentationAsync(target, netId, mode));
    }

    private static async Task RunPresentationAsync(
        Creature target,
        ulong playerNetId,
        DanmakuSoulDeathAnimation.PresentationMode mode)
    {
        DanmakuSoul? ephemeralSoul = null;
        try
        {
            #region agent log
            DanmakuSyncDebugLog.Write(
                "DanmakuDeathHandler.cs:RunPresentationAsync",
                "presentation started",
                new
                {
                    playerNetId,
                    mode = mode.ToString(),
                    gateBlocking = DanmakuDeathPresentationGate.IsBlocking,
                    hostAttached = DanmakuDeathPresentationHost.HasInstance,
                    arenaVisible = DanmakuArenaHost.IsVisible,
                    netRole = RunManager.Instance?.NetService.Type.ToString(),
                },
                "G");
            #endregion

            // 黑屏不依赖 soul：非弹幕阶段常无 arena soul，原先会整段跳过 PlayAsync。
            if (mode == DanmakuSoulDeathAnimation.PresentationMode.FullWithBlackScreen)
                DanmakuDeathPresentationHost.ShowBlackScreen();

            if (DanmakuArenaHost.Arena?.SplitSouls is { } split
                && split.TryGetPlayerHalves(playerNetId, out var left, out var right))
            {
                split.HidePlayerFrames(playerNetId);
                await DanmakuSoulDeathAnimation.PlaySplitAsync(left, right, target.Player, mode);
            }
            else
            {
                var resolved = ResolveSoulForPresentation(target, mode);
                ephemeralSoul = resolved.EphemeralSoul;
                var soul = resolved.Soul;
                if (soul != null && GodotObject.IsInstanceValid(soul.Node))
                {
                    soul.SetDanmakuParticipation(false);
                    await DanmakuSoulDeathAnimation.PlayAsync(
                        soul,
                        target.Player,
                        mode,
                        resolved.ShatterCenterGlobal);
                }
                else
                {
                    #region agent log
                    DanmakuSyncDebugLog.Write(
                        "DanmakuDeathHandler.cs:RunPresentationAsync",
                        "soul missing",
                        new
                        {
                            playerNetId,
                            arenaAttached = DanmakuArenaHost.Arena != null,
                            arenaVisible = DanmakuArenaHost.IsVisible,
                            netRole = RunManager.Instance?.NetService.Type.ToString(),
                        },
                        "H");
                    #endregion
                    MainFile.Logger.Warn($"DanmakuDeathHandler: soul missing for player {playerNetId}");
                }
            }

            // 碎裂结束后从 arena 字典移除并释放，避免 HideBlackScreen 清层后
            // DanmakuSoulVisibility 仍对已销毁 Control 调 SetVisible。
            RemoveDeadSoul(playerNetId);

            if (mode == DanmakuSoulDeathAnimation.PresentationMode.FragmentOnly)
                return;

            var choice = await GetSharedDecisionAsync();
            await ApplyDecisionOnceAsync(choice);
        }
        finally
        {
            if (ephemeralSoul != null && GodotObject.IsInstanceValid(ephemeralSoul.Node))
                ephemeralSoul.Node.QueueFree();

            ActivePresentations.Remove(playerNetId);
        }
    }

    /// <summary>
    /// 弹幕阶段：用框内 soul 当前位置碎裂；非弹幕阶段：在玩家 CenterPos 碎裂（必要时创建临时 soul）。
    /// </summary>
    private static ResolvedDeathSoul ResolveSoulForPresentation(
        Creature target,
        DanmakuSoulDeathAnimation.PresentationMode mode)
    {
        var player = target.Player;
        var arenaSoul = DanmakuArenaHost.Arena?.TryGetSoulForPlayer(player);
        var arenaSoulValid = arenaSoul != null && GodotObject.IsInstanceValid(arenaSoul.Node);
        var usePlayerCenter = !DanmakuArenaHost.IsVisible;
        var playerCenter = DanmakuPlayerAnchor.TryGetPlayerCenterGlobal(player);

        if (!usePlayerCenter && arenaSoulValid)
            return new ResolvedDeathSoul(arenaSoul, null, null);

        var shatterCenter = playerCenter
            ?? (arenaSoulValid ? arenaSoul!.GetGlobalHitboxCenter() : null);

        if (arenaSoulValid)
            return new ResolvedDeathSoul(arenaSoul, null, shatterCenter);

        if (shatterCenter == null)
            return new ResolvedDeathSoul(null, null, null);

        var parent = mode == DanmakuSoulDeathAnimation.PresentationMode.FullWithBlackScreen
            ? GetPresentationAnimationLayer()
            : DanmakuArenaHost.Arena?.GetSoulTransitionParent() ?? GetPresentationAnimationLayer();
        if (parent == null)
            return new ResolvedDeathSoul(null, null, shatterCenter);

        var ephemeral = CreateEphemeralDeathSoul(player, parent, shatterCenter.Value);
        return new ResolvedDeathSoul(ephemeral, ephemeral, shatterCenter);
    }

    private static Control? GetPresentationAnimationLayer()
    {
        DanmakuDeathPresentationHost.EnsureAttached();
        return DanmakuDeathPresentationHost.HasInstance
            ? DanmakuDeathPresentationHost.Instance.AnimationLayer
            : null;
    }

    private static DanmakuSoul CreateEphemeralDeathSoul(Player? player, Control parent, Vector2 centerGlobal)
    {
        var soul = DanmakuSoul.Create();
        soul.Node.Name = "DeathPresentationSoul";
        soul.BindPlayer(player);
        soul.SetInputEnabled(false);
        soul.SetDanmakuParticipation(false);
        parent.AddChildSafely(soul.Node);
        soul.SetGlobalHitboxCenter(centerGlobal);
        soul.SetSoulVisible(true);
        return soul;
    }

    private readonly record struct ResolvedDeathSoul(
        DanmakuSoul? Soul,
        DanmakuSoul? EphemeralSoul,
        Vector2? ShatterCenterGlobal);

    private static void BeginAllDeathSessionOnce()
    {
        if (_allDeathSessionStarted)
            return;

        _allDeathSessionStarted = true;
        DanmakuDeathPresentationGate.BeginBlocking();
        DanmakuDeathGraceController.ArmFloorRetry();
        // 停掉 soul 输入与 H 键显隐帧回调，避免黑幕清层 QueueFree 后仍 SetVisible。
        DanmakuArenaHost.Arena?.SetSoulsInputEnabled(false);
        DanmakuArenaHost.Arena?.BulletField.PauseSimulation();
    }

    private static async Task<DanmakuDeathDecisionPopup.Choice> GetSharedDecisionAsync()
    {
        _sharedDecisionTask ??= RunSharedDecisionAsync();
        return await _sharedDecisionTask;
    }

    private static async Task<DanmakuDeathDecisionPopup.Choice> RunSharedDecisionAsync()
    {
        await WaitSeconds(PostShardDelaySeconds);
        DanmakuDefeatMusic.Start();
        return await DanmakuDeathDecisionPopup.ShowAndWaitAsync();
    }

    private static async Task ApplyDecisionOnceAsync(DanmakuDeathDecisionPopup.Choice choice)
    {
        if (_decisionApplied)
            return;

        _decisionApplied = true;
        switch (choice)
        {
            case DanmakuDeathDecisionPopup.Choice.GiveUp:
                await DanmakuDeathGraceController.ConfirmGiveUpAsync();
                break;
            case DanmakuDeathDecisionPopup.Choice.Retry:
                await DanmakuDeathGraceController.ConfirmRetryAsync();
                break;
        }

        ResetAllDeathSessionState();
    }

    private static void ResetAllDeathSessionState()
    {
        ActivePresentations.Clear();
        _allDeathSessionStarted = false;
        _decisionApplied = false;
        _sharedDecisionTask = null;
        DanmakuDeathDecisionVoteSync.Reset();
        DanmakuDeathGraceController.ClearState();
        DanmakuDeathPresentationGate.Reset();
        DanmakuDefeatMusic.Stop();
        DanmakuDeathPresentationHost.HideBlackScreen();
        DanmakuDeathPresentationHost.Detach();
        DanmakuArenaHost.Detach();
    }

    private static async Task WaitSeconds(float seconds)
    {
        DanmakuDeathPresentationHost.EnsureAttached();
        var parent = DanmakuDeathPresentationHost.Instance.AnimationLayer;
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            var delta = await parent.AwaitProcessFrame();
            elapsed += delta;
        }
    }

    private static DanmakuSoulDeathAnimation.PresentationMode ResolvePresentationMode()
    {
        var combatState = CombatManager.Instance?.DebugOnlyGetState();
        if (combatState == null)
            return DanmakuSoulDeathAnimation.PresentationMode.FullWithBlackScreen;

        var alivePlayers = combatState.Players.Count(p => p.Creature is { IsDead: false });
        return alivePlayers > 0
            ? DanmakuSoulDeathAnimation.PresentationMode.FragmentOnly
            : DanmakuSoulDeathAnimation.PresentationMode.FullWithBlackScreen;
    }

    private static void RemoveDeadSoul(ulong playerNetId) =>
        DanmakuArenaHost.Arena?.RemoveSoul(playerNetId);

    private static void OnCombatEnded(CombatRoom room)
    {
        if (!DanmakuCombatGate.WasDanmakuCombat(room))
            return;

        if (DanmakuDeathGraceController.IsRetryInProgress || DanmakuDeathPresentationHost.IsHoldingWhiteCover)
            return;

        if (IsAwaitingAllDeathDecision)
        {
            #region agent log
            DanmakuSyncDebugLog.Write(
                "DanmakuDeathHandler.cs:OnCombatEnded",
                "skipped cleanup during all-death decision",
                new { netRole = RunManager.Instance?.NetService.Type.ToString() },
                "G");
            #endregion
            return;
        }

        ResetAllDeathSessionState();
    }
}
