using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>同场的并行招式共享开框和收尾，任务和取消状态随本次开框结束。</summary>
internal static class DanmakuPhase
{
    private const float MoveTimeoutSeconds = 120f;
    private const float ResolveTimeoutSeconds = 12f;

    private sealed class Session(ICombatState combat, NCombatRoom room)
    {
        internal ICombatState Combat { get; } = combat;
        internal NCombatRoom Room { get; } = room;
        internal DanmakuPhaseId Id { get; } = DanmakuCombatSession.For(combat).BeginPhase(combat);
        internal CancellationTokenSource Cancellation { get; } = new();
        internal TaskCompletionSource ArenaReady { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Finished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int ActiveMoves { get; set; }
        internal bool Closing { get; set; }
    }

    private static readonly AsyncLocal<Session?> MoveSession = new();
    private static Session? _current;

    internal static bool IsActive => _current != null;
    internal static bool WillHideArenaAfterThisMove =>
        ReferenceEquals(MoveSession.Value, _current) && _current?.ActiveMoves == 1;

    internal static bool CanUseCurrentArena => MoveSession.Value is not { } session || IsCurrent(session);
    internal static CancellationToken MoveCancellation => MoveSession.Value?.Cancellation.Token ?? default;

    internal static DanmakuPhaseId? CurrentId =>
        _current is { Closing: false } session && IsCurrent(session) ? session.Id : null;

    internal static bool OwnsPhase(DanmakuPhaseId id) =>
        _current is { } session && session.Id == id && IsCurrent(session);

    internal static bool CanReceive(DanmakuPhaseId id)
    {
        if (CurrentId == id)
            return true;

        var state = CombatManager.Instance?.DebugOnlyGetState();
        return CombatManager.Instance?.IsInProgress == true && state != null
            && state.CurrentSide == CombatSide.Enemy
            && DanmakuCombatSession.For(state).PeekPhase(state) == id;
    }

    internal static async Task RunAsync(Func<Task> moveBody)
    {
        var combat = CombatManager.Instance?.DebugOnlyGetState();
        var room = NCombatRoom.Instance;
        if (combat == null || room == null || !CanUseCurrentArena)
            return;

        while (_current is { } previous)
        {
            if (!IsCurrent(previous))
            {
                DanmakuArenaHost.Detach();
                break;
            }

            if (!previous.Closing)
                break;

            await previous.Finished.Task;
            previous.Cancellation.Token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(combat, CombatManager.Instance?.DebugOnlyGetState())
                || !ReferenceEquals(room, NCombatRoom.Instance))
                throw new OperationCanceledException("The combat room changed while waiting for the arena to close.");
        }

        var session = _current ??= new Session(combat, room);
        var opensArena = session.ActiveMoves++ == 0;
        var previousContext = MoveSession.Value;
        MoveSession.Value = session;

        using var suppression = DanmakuShortcutSuppression.Begin();
        try
        {
            DanmakuDebugOverride.OnDanmakuPhaseEntering();
            DanmakuSoulColorOverride.OnDanmakuPhaseEntering();
            DanmakuGreenSoulTurn.OnDanmakuPhaseEntering();

            if (opensArena)
            {
                await AwaitWithBudgetAsync(OpenArenaAsync(), session, MoveTimeoutSeconds, "opening the arena");
                session.ArenaReady.TrySetResult();
            }
            else
            {
                await session.ArenaReady.Task;
            }

            session.Cancellation.Token.ThrowIfCancellationRequested();
            await AwaitWithBudgetAsync(moveBody(), session, MoveTimeoutSeconds, "running the move", allowExploration: true);
            session.Cancellation.Token.ThrowIfCancellationRequested();
        }
        catch
        {
            if (ReferenceEquals(_current, session))
                DanmakuArenaHost.Detach();
            throw;
        }
        finally
        {
            try
            {
                if (--session.ActiveMoves == 0 && IsCurrent(session))
                    await CloseAsync(session);
            }
            finally
            {
                MoveSession.Value = previousContext;
            }
        }
    }

    internal static void Cancel()
    {
        var session = _current;
        if (session == null)
            return;

        _current = null;
        session.Cancellation.Cancel();
        session.ArenaReady.TrySetCanceled(session.Cancellation.Token);
        session.Finished.TrySetResult();
        ResetGameplay(null);
        DanmakuGreenSoulTurn.OnPhaseExited();
    }

    private static bool IsCurrent(Session session) =>
        ReferenceEquals(_current, session)
        && ReferenceEquals(session.Combat, CombatManager.Instance?.DebugOnlyGetState())
        && ReferenceEquals(session.Room, NCombatRoom.Instance)
        && GodotObject.IsInstanceValid(session.Room)
        && !session.Room.IsQueuedForDeletion();

    private static async Task OpenArenaAsync()
    {
        await DanmakuArenaHost.ShowWithSoulAppearAsync();
        MoveCancellation.ThrowIfCancellationRequested();
        await DanmakuCombatPerformance.PlayFirstDanmakuIntroAsync();
        MoveCancellation.ThrowIfCancellationRequested();
        BBT_STR.Achievements.StrAchievementTracker.NotifySoulColorInUse();
    }

    private static async Task CloseAsync(Session session)
    {
        session.Closing = true;
        try
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync().WaitAsync(session.Cancellation.Token);
            var arena = DanmakuArenaHost.Arena;
            ResetGameplay(arena);
            try
            {
                await AwaitWithBudgetAsync(
                    DanmakuArenaHost.HideWithSoulDisappearAsync(), session, ResolveTimeoutSeconds, "closing the arena");
            }
            catch (TimeoutException) when (arena != null && IsCurrent(session))
            {
                MainFile.Logger.Warn($"Danmaku phase {session.Id} is clearing a stalled arena transition.");
                DanmakuArenaHost.ForceHide(arena);
                arena = null;
            }
            session.Cancellation.Token.ThrowIfCancellationRequested();
            arena?.BulletField.ForceEndSimulation();
            await AwaitWithBudgetAsync(
                DanmakuBulletResolveAction.WaitForPendingHitsAsync(session.Cancellation.Token),
                session, ResolveTimeoutSeconds, "settling pending hits");
        }
        catch
        {
            if (ReferenceEquals(_current, session))
                DanmakuArenaHost.Detach();
            throw;
        }
        finally
        {
            if (IsCurrent(session))
            {
                DanmakuGreenSoulTurn.OnPhaseExited();
                _current = null;
            }
            session.Finished.TrySetResult();
        }
    }

    private static void ResetGameplay(DanmakuArena? arena)
    {
        if (arena != null)
        {
            foreach (var soul in arena.Souls)
                soul.ClearStackedSpeedMultiplier();
        }

        DanmakuYellowSoulGameplay.Reset();
        DanmakuBlueSoulGameplay.Reset();
        DanmakuCyanSoulGameplay.Reset();
        DanmakuGreenSoulGameplay.Reset();
        DanmakuInkletSlip.Clear();
        DanmakuSoulColorOverride.ClearActive();
        DanmakuInvulnerability.ResetHitDuration();
    }

    private static async Task AwaitWithBudgetAsync(
        Task task, Session session, float seconds, string operation, bool allowExploration = false)
    {
        if (task.IsCompleted)
        {
            await task;
            return;
        }

        // Only the watchdog uses wall time. The action and all Godot access stay on the game thread.
        using var watchdog = CancellationTokenSource.CreateLinkedTokenSource(session.Cancellation.Token);
        var timeout = WatchBudgetAsync(session, seconds, operation, allowExploration, watchdog.Token);
        try
        {
            await await Task.WhenAny(task, timeout);
        }
        finally
        {
            watchdog.Cancel();
            if (!task.IsCompleted)
                _ = MegaCrit.Sts2.Core.Helpers.TaskHelper.RunSafely(task);
        }
    }

    private static async Task WatchBudgetAsync(
        Session session, float seconds, string operation, bool allowExploration, CancellationToken cancellation)
    {
        var last = Time.GetTicksMsec();
        while (seconds > 0f)
        {
            await Task.Delay(50, cancellation);
            cancellation.ThrowIfCancellationRequested();
            if (!IsCurrent(session))
            {
                if (ReferenceEquals(_current, session))
                    DanmakuArenaHost.Detach();
                session.Cancellation.Token.ThrowIfCancellationRequested();
            }

            var now = Time.GetTicksMsec();
            // The exploration room ends when the players exit it, and has no gameplay timer.
            if (!DanmakuDeathPresentationGate.IsBlocking && !DanmakuDeathHandler.IsAwaitingAllDeathDecision
                && !DanmakuTimeStopController.IsActive && !DanmakuArenaHost.IsOverlayBlocking()
                && RunManager.Instance?.IsPaused != true
                && Engine.GetMainLoop() is SceneTree { Paused: false }
                && (!allowExploration || DanmakuCelesteRoomHost.Active == null))
                seconds -= (now - last) / 1000f;
            last = now;
        }

        throw new TimeoutException($"Danmaku phase {session.Id} timed out while {operation}.");
    }
}
