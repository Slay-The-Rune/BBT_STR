using System.Runtime.ExceptionServices;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>同一弹幕阶段中的招式共用开框信号、动画和尾弹引用。在游戏场景线程推进。</summary>
internal static class DanmakuPhase
{
    private const float MoveTimeoutSeconds = 120f;
    private const float LingerTimeoutSeconds = 12f;
    private const float RecoveryTimeoutSeconds = 3f;

    private static readonly AsyncLocal<Phase?> WorkPhase = new();
    private static readonly AsyncLocal<bool> WorkOwnsLayout = new();
    private static Phase? _current;

    private static Phase? Current => _current is { } phase && IsCurrentCombat(phase.Combat) ? phase : null;

    internal static bool IsActive => Current is { References: > 0, Closing: false };
    internal static bool IsSettled => Current == null
        && !DanmakuArenaHost.IsVisible
        && DanmakuArenaHost.Arena?.BulletField.IsSimulationActive != true;
    internal static bool WillHideArenaAfterThisMove =>
        WorkPhase.Value is { References: 1, Closing: false } phase && ReferenceEquals(Current, phase);
    internal static CancellationToken WorkCancellation => WorkPhase.Value?.Token ?? default;
    internal static bool CanAccessArena => WorkPhase.Value is not { } phase
        || (!phase.Token.IsCancellationRequested && ReferenceEquals(Current, phase));

    internal static DanmakuArenaOpenConfig? WorkOpenConfig => WorkPhase.Value?.OpenConfig;

    // 必须持有仍有效的阶段；无阶段上下文的回调也不能取得临时魂状态的写权限。
    internal static bool TryUpdateArenaState(Action update)
    {
        if (WorkPhase.Value is not { Closing: false } phase || !ReferenceEquals(Current, phase)
            || phase.Token.IsCancellationRequested)
            return false;
        update();
        return true;
    }

    // 清理可能在另一个异步上下文迟到；捕获阶段身份，不能只认复用的节点地址。
    internal static Func<bool> CaptureArenaStateAccess()
    {
        var phase = WorkPhase.Value;
        return () => phase is { Closing: false } && ReferenceEquals(Current, phase)
            && !phase.Token.IsCancellationRequested;
    }

    internal static bool CanChangeLayout => WorkOwnsLayout.Value
        && WorkPhase.Value is { Closing: false } phase && !phase.Token.IsCancellationRequested
        && ReferenceEquals(Current, phase);

    // 开场教学中的红魂转橙魂由开启者推进，加入者不能重选共享布局。
    internal static bool TryTransitionToOrange()
    {
        if (!CanChangeLayout || WorkPhase.Value is not { } phase)
            return false;
        phase.OpenConfig = DanmakuArenaOpenSetup.Orange();
        DanmakuSoulColorOverride.Activate(DanmakuSoulColor.Orange);
        return true;
    }

    internal static void Register()
    {
        var manager = CombatManager.Instance!;
        manager.CombatSetUp += combat =>
        {
            if (_current is { } previous && !ReferenceEquals(previous.Combat, combat))
                CancelCurrentCombat();
        };
        manager.CombatEnded += room =>
        {
            if (_current is { } phase && ReferenceEquals(phase.Combat, room.CombatState))
                CancelCurrentCombat();
        };
    }

    internal static void CancelCurrentCombat()
    {
        if (_current is { } phase)
        {
            try { Abort(phase); }
            catch (Exception error) { MainFile.Logger.Warn($"取消弹幕阶段时清理失败：{error}"); }
            finally
            {
                if (ReferenceEquals(_current, phase))
                    _current = null;
            }
        }
    }

    internal static void ThrowIfWorkCancelled()
    {
        if (WorkPhase.Value is { } phase)
            EnsureCurrent(phase);
    }

    internal static async Task RunAsync(Func<Task> moveBody, DanmakuArenaOpenConfig? arenaOpen = null)
    {
        ThrowIfWorkCancelled();
        var combat = CombatManager.Instance?.DebugOnlyGetState();
        if (combat == null || !IsCurrentCombat(combat))
            return;

        // 同一战斗的新阶段必须等前一阶段退场。战斗切换时，新阶段可以立即接管。
        while (Current is { Closing: true } closing)
        {
            await closing.Closed.Task;
            if (!IsCurrentCombat(combat))
                return;
            closing.Failure?.Throw();
        }

        if (!IsCurrentCombat(combat))
            return;

        var phase = Current;
        var opens = phase == null;
        if (phase == null)
        {
            CancelCurrentCombat();
            phase = _current = new Phase(combat, arenaOpen ?? DanmakuArenaOpenConfig.Default);
        }

        phase.References++;
        phase.RunningMoves++;
        var previous = WorkPhase.Value;
        var previousOwner = WorkOwnsLayout.Value;
        WorkPhase.Value = phase;
        WorkOwnsLayout.Value = opens;
        try
        {
            var work = RunMoveAsync(phase, opens, moveBody);
            if (!phase.Watching && !work.IsCompleted)
            {
                phase.Watching = true;
                _ = TaskHelper.RunSafely(WatchMovesAsync(phase));
            }
            try
            {
                await work.WaitAsync(phase.Token);
            }
            catch (OperationCanceledException) when (phase.Token.IsCancellationRequested || !IsCurrentCombat(combat))
            {
                // 游戏自身的等待可能在阶段取消之后才返回。观察其异常，但不阻塞下一场。
                if (!work.IsCompletedSuccessfully)
                    _ = ObserveCancelledMoveAsync(work);
                if (!phase.Token.IsCancellationRequested)
                    Abort(phase);
                phase.Failure?.Throw();
            }
            catch (Exception error) when (phase.Token.IsCancellationRequested || !IsCurrentCombat(combat))
            {
                if (!phase.Token.IsCancellationRequested)
                    Abort(phase);
                phase.Failure?.Throw();
                MainFile.Logger.Warn($"已结束的弹幕招式退出时发生异常：{error}");
            }
            catch (Exception error)
            {
                Abort(phase, error);
                throw;
            }
        }
        finally
        {
            try
            {
                phase.RunningMoves--;
                if (phase.RunningMoves == 0)
                {
                    phase.MoveElapsed = 0f;
                    if (ReferenceEquals(Current, phase) && !phase.Token.IsCancellationRequested)
                        DanmakuShortcutSuppression.HoldFor(0.5f);
                }
                await ReleaseAsync(phase);
            }
            finally
            {
                WorkPhase.Value = previous;
                WorkOwnsLayout.Value = previousOwner;
            }
        }
    }

    private static async Task RunMoveAsync(Phase phase, bool opens, Func<Task> moveBody)
    {
        DanmakuDebugOverride.OnDanmakuPhaseEntering();
        if (opens)
        {
            DanmakuSoulColorOverride.OnDanmakuPhaseEntering(phase.OpenConfig.SoulColor);
            phase.OpenConfig = DanmakuArenaOpenSetup.Capture(phase.OpenConfig);
            DanmakuArenaOpenSetup.Activate(phase.OpenConfig);
            DanmakuGreenSoulTurn.OnDanmakuPhaseEntering();
            DanmakuNetworkPhase.Begin(phase.Combat);
            await DanmakuCombatPerformance.EnsureFirstDanmakuIntroAsync();
            EnsureCurrent(phase);
            if (!DanmakuCombatPerformance.TryConsumeIntroArena())
                await DanmakuArenaHost.ShowWithSoulAppearAsync();
            EnsureCurrent(phase);
            BBT_STR.Achievements.StrAchievementTracker.NotifySoulColorInUse();
            phase.Ready.TrySetResult();
        }
        else
        {
            await phase.Ready.Task.WaitAsync(phase.Token);
        }

        EnsureCurrent(phase);
        await moveBody();
        EnsureCurrent(phase);
    }

    private static async Task ObserveCancelledMoveAsync(Task work)
    {
        try { await work; }
        catch (OperationCanceledException) { }
        catch (Exception error) { MainFile.Logger.Warn($"已取消的弹幕招式退出时发生异常：{error}"); }
    }

    /// <summary>尾弹延长当前阶段，释放时只归还自己的引用。</summary>
    internal static ArenaLease? TryRetainArena()
    {
        if (WorkPhase.Value is not { Closing: false } phase || !ReferenceEquals(Current, phase))
            return null;

        phase.References++;
        return new ArenaLease(phase);
    }

    private static bool PausesBudget => DanmakuDeathPresentationGate.IsBlocking
        || DanmakuDeathHandler.IsAwaitingAllDeathDecision || DanmakuTimeStopController.IsActive
        || DanmakuBlueSoulGameplay.IsDashFreezeActive || RunManager.Instance?.IsPaused == true;

    // Traversal is paced by the players. Keep watching for cancellation, a stuck
    // opening, or a concurrent timed move, without timing out an open map.
    private static bool CountsAgainstMoveLimit(Phase phase) =>
        phase.RunningMoves > 0 && !PausesBudget
        && !(phase.RunningMoves == 1 && (phase.OpenConfig.WaitingForPlayers?.Invoke() == true ||
            phase.OpenConfig.Layout == DanmakuArenaLayout.Celeste && phase.Ready.Task.IsCompletedSuccessfully));

    private static async Task WatchMovesAsync(Phase phase)
    {
        while (!phase.Closing && ReferenceEquals(Current, phase))
        {
            var advancing = CountsAgainstMoveLimit(phase);
            var delta = await DanmakuFrameWait.NextClampedProcessDeltaAsync();
            if (phase.Closing || !ReferenceEquals(Current, phase))
                break;

            if (advancing && CountsAgainstMoveLimit(phase))
                phase.MoveElapsed += delta;

            if (phase.MoveElapsed >= MoveTimeoutSeconds)
            {
                Abort(phase, new TimeoutException("弹幕招式在有效运行时间内未完成，当前回合已停止结算。"));
                return;
            }
        }

        if (ReferenceEquals(_current, phase) && !IsCurrentCombat(phase.Combat))
            Abort(phase);
    }

    /// <summary>在发牌与校验前等残弹、退场及未处理的命中全部完成。</summary>
    internal static async Task<bool> WaitUntilClearAsync(ICombatState? combat, CancellationToken cancellationToken = default)
    {
        var elapsed = 0f;
        var recovered = false;
        while (IsCurrentCombat(combat, cancellationToken))
        {
            var phase = Current;
            phase?.Failure?.Throw();
            var paused = PausesBudget;
            if (IsSettled && !paused && !DanmakuBulletNetworkState.HasPending(combat))
                return true;

            var delta = await DanmakuFrameWait.NextClampedProcessDeltaAsync();
            if (!IsCurrentCombat(combat, cancellationToken))
                return false;
            if (!ReferenceEquals(phase, Current))
            {
                elapsed = 0f;
                recovered = false;
                continue;
            }
            phase?.Failure?.Throw();
            if (paused || PausesBudget || phase is { RunningMoves: > 0 })
                continue;
            if (IsSettled && !DanmakuBulletNetworkState.HasPending(combat))
                return true;

            elapsed += delta;
            if (elapsed < (recovered ? RecoveryTimeoutSeconds : LingerTimeoutSeconds))
                continue;
            if (recovered)
            {
                var error = new TimeoutException("弹幕清场或命中结算超时，已停止当前回合结算。");
                if (phase != null)
                    Abort(phase, error);
                throw error;
            }

            MainFile.Logger.Warn("弹幕收尾超时，正在清理残留弹体。");
            DanmakuArenaHost.Arena?.BulletField.ForceEndSimulation();
            if (!IsActive && phase is not { Closing: true })
                DanmakuArenaHost.Hide();
            elapsed = 0f;
            recovered = true;
        }
        return false;
    }

    internal static bool IsCurrentCombat(ICombatState? combat, CancellationToken cancellationToken = default) =>
        !cancellationToken.IsCancellationRequested && combat != null
        && CombatManager.Instance is { IsInProgress: true } manager
        && ReferenceEquals(manager.DebugOnlyGetState(), combat);

    internal static async Task RunThenSettleAsync(Func<Task> moveBody, Func<Task> settle)
    {
        var combat = CombatManager.Instance?.DebugOnlyGetState();
        await RunAsync(moveBody);
        if (await WaitUntilClearAsync(combat) && IsCurrentCombat(combat))
            await settle();
    }

    private static void EnsureCurrent(Phase phase)
    {
        phase.Token.ThrowIfCancellationRequested();
        if (!ReferenceEquals(Current, phase))
            throw new OperationCanceledException("弹幕招式所属阶段已结束。");
    }

    private static async Task ReleaseAsync(Phase phase)
    {
        // 尾弹租约可能从无招式上下文的回调归还，退场动画仍须携带旧阶段身份。
        var previous = WorkPhase.Value;
        WorkPhase.Value = phase;
        try { await ReleaseOwnedAsync(phase); }
        finally { WorkPhase.Value = previous; }
    }

    private static async Task ReleaseOwnedAsync(Phase phase)
    {
        if (--phase.References != 0 || phase.Closing || !ReferenceEquals(Current, phase))
            return;

        phase.Closing = true;
        Task? animation = null;
        try
        {
            DanmakuNetworkPhase.End(phase.Combat);
            await DanmakuFogmogHitSession.WaitBeforeArenaExitAsync(phase.Combat, phase.Token);
            EnsureCurrent(phase);
            ResetSoulGameplay(phase);
            animation = DanmakuArenaHost.HideWithSoulDisappearAndAwaitAsync();
            await animation.WaitAsync(phase.Token);
            EnsureCurrent(phase);
            Finish(phase);
        }
        catch (OperationCanceledException) when (phase.Token.IsCancellationRequested || !IsCurrentCombat(phase.Combat))
        {
            if (animation != null && !animation.IsCompletedSuccessfully)
                _ = ObserveCancelledMoveAsync(animation);
            Abort(phase);
            phase.Failure?.Throw();
        }
        catch (Exception error) when (phase.Token.IsCancellationRequested || !IsCurrentCombat(phase.Combat))
        {
            Abort(phase);
            phase.Failure?.Throw();
            MainFile.Logger.Warn($"已结束的弹幕阶段退场时发生异常：{error}");
        }
        catch (Exception error)
        {
            Abort(phase, error);
            throw;
        }
    }

    private static void Abort(Phase phase, Exception? error = null)
    {
        if (phase.Token.IsCancellationRequested)
            return;

        phase.Closing = true;
        phase.Failure = error == null ? null : ExceptionDispatchInfo.Capture(error);
        phase.Cancel();
        if (!ReferenceEquals(_current, phase))
        {
            phase.Closed.TrySetResult();
            return;
        }

        // 清理由仍然持有阶段的协调器执行，取消后的招式自身已无权访问场地。
        var previous = WorkPhase.Value;
        WorkPhase.Value = null;
        try
        {
            DanmakuNetworkPhase.End(phase.Combat);
            var liveCombat = CombatManager.Instance?.DebugOnlyGetState();
            if (liveCombat != null && !ReferenceEquals(liveCombat, phase.Combat))
                return;

            if (!DanmakuDeathPresentationGate.IsBlocking && !DanmakuDeathHandler.IsAwaitingAllDeathDecision)
            {
                ResetSoulGameplay(phase);
                DanmakuArenaHost.Arena?.BulletField.ForceEndSimulation();
                DanmakuArenaHost.Hide();
            }
        }
        finally
        {
            try { Finish(phase); }
            finally { WorkPhase.Value = previous; }
        }
    }

    private static void Finish(Phase phase)
    {
        try
        {
            if (ReferenceEquals(_current, phase))
            {
                var liveCombat = CombatManager.Instance?.DebugOnlyGetState();
                if (liveCombat == null || ReferenceEquals(liveCombat, phase.Combat))
                {
                    DanmakuSoulColorOverride.ClearActive();
                    DanmakuGreenSoulTurn.OnPhaseExited();
                }
            }
        }
        finally
        {
            if (phase.Failure == null && ReferenceEquals(_current, phase))
                _current = null;
            phase.Cancel();
            phase.Closed.TrySetResult();
        }
    }

    private static void ResetSoulGameplay(Phase phase)
    {
        if (phase.SoulsReset || !ReferenceEquals(_current, phase))
            return;
        phase.SoulsReset = true;

        DanmakuCombatPerformance.ClearIntroArena();
        var arena = DanmakuArenaHost.Arena;
        if (arena != null)
            foreach (var soul in arena.Souls)
                soul.ClearStackedSpeedMultiplier();

        var stampOrange = DanmakuOrangeSoulGameplay.IsActive;
        DanmakuYellowSoulGameplay.Reset();
        DanmakuBlueSoulGameplay.Reset();
        DanmakuCyanSoulGameplay.Reset();
        DanmakuOrangeSoulGameplay.Reset();
        DanmakuGreenSoulGameplay.Reset();
        DanmakuPurpleSoulGameplay.Reset();
        DanmakuInkletSlip.Clear();
        if (stampOrange && arena != null)
            foreach (var soul in arena.Souls)
                soul.StampActiveSoulColor();
        DanmakuInvulnerability.ResetHitDuration();
    }

    internal sealed class ArenaLease(Phase phase)
    {
        private Phase? _phase = phase;

        internal bool IsCurrent =>
            _phase is { Closing: false } current && ReferenceEquals(Current, current);
        internal CancellationToken Token { get; } = phase.Token;

        internal Task ReleaseAsync()
        {
            var owned = Interlocked.Exchange(ref _phase, null);
            return owned == null ? Task.CompletedTask : DanmakuPhase.ReleaseAsync(owned);
        }
    }

    internal sealed class Phase(ICombatState combat, DanmakuArenaOpenConfig openConfig)
    {
        private readonly CancellationTokenSource _cancellation = new();
        internal ICombatState Combat { get; } = combat;
        internal DanmakuArenaOpenConfig OpenConfig { get; set; } = openConfig;
        internal CancellationToken Token => _cancellation.Token;
        internal TaskCompletionSource Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Closed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal ExceptionDispatchInfo? Failure;
        internal int References;
        internal int RunningMoves;
        internal float MoveElapsed;
        internal bool Closing;
        internal bool SoulsReset;
        internal bool Watching;

        internal void Cancel()
        {
            _cancellation.Cancel();
            Ready.TrySetCanceled(Token);
        }
    }
}
