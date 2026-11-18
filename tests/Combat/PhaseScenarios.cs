using BBT_STR.Combat;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;

internal static class PhaseScenarios
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(5);

    internal static async Task RunAsync(CombatManager manager, Action<bool, string> check)
    {
        var frame = new TaskCompletionSource<float>(TaskCreationOptions.RunContinuationsAsynchronously);
        DanmakuFrameWait.NextFrame = () => frame.Task;
        try
        {
            await ParallelOpenAndCloseAsync(manager, check);
            await OpeningFaultAsync(manager, check);
            await CancelledOpenAsync(manager, check);
            await CancelledCloseAsync(manager, check);
            await TailAndEnemyIsolationAsync(manager, check);
            await CancelledWithAllDeathVoteAsync(manager, check);
        }
        finally
        {
            DanmakuFrameWait.NextFrame = null;
            frame.SetResult(0.05f);
        }

        await MoveDeadlineAsync(manager, check);
    }

    private static async Task ParallelOpenAndCloseAsync(CombatManager manager, Action<bool, string> check)
    {
        manager.StartCombat(new State());
        var opening = NewGate();
        var closing = NewGate();
        var closeStarted = NewGate();
        var bothMoved = NewGate();
        var shows = DanmakuArenaHost.ShowCount;
        var hides = DanmakuArenaHost.HideCount;
        var moves = 0;
        DanmakuArenaHost.OnShow = () => opening.Task;
        DanmakuArenaHost.OnHide = () =>
        {
            closeStarted.SetResult();
            return closing.Task;
        };

        Task Move()
        {
            if (Interlocked.Increment(ref moves) == 2)
                bothMoved.SetResult();
            return Task.CompletedTask;
        }

        var first = DanmakuPhase.RunAsync(Move);
        var second = DanmakuPhase.RunAsync(Move);
        check(moves == 0 && DanmakuArenaHost.ShowCount == shows + 1, "parallel moves wait for one shared opening");
        opening.SetResult();
        await bothMoved.Task.WaitAsync(Deadline);
        await Task.WhenAny(first, second).WaitAsync(Deadline);
        await closeStarted.Task.WaitAsync(Deadline);
        // Exactly one of the parallel moves is still waiting for the shared close.
        check(!Task.WhenAll(first, second).IsCompleted, "the last parallel move owns the shared close");

        var nextStarted = false;
        var next = DanmakuPhase.RunAsync(() =>
        {
            nextStarted = true;
            return Task.CompletedTask;
        });
        check(!nextStarted && DanmakuArenaHost.ShowCount == shows + 1, "same-combat successor waits for preceding close");
        DanmakuArenaHost.OnShow = null;
        DanmakuArenaHost.OnHide = null;
        closing.SetResult();
        await Task.WhenAll(first, second, next).WaitAsync(Deadline);
        check(nextStarted && DanmakuArenaHost.ShowCount == shows + 2
            && DanmakuArenaHost.HideCount == hides + 2 && DanmakuPhase.IsSettled,
            "next phase opens and closes independently");
    }

    private static async Task OpeningFaultAsync(CombatManager manager, Action<bool, string> check)
    {
        var state = new State();
        manager.StartCombat(state);
        var opening = NewGate();
        var fault = new InvalidOperationException("injected opening failure");
        var moved = false;
        DanmakuArenaHost.OnShow = () => opening.Task;
        Task Move()
        {
            moved = true;
            return Task.CompletedTask;
        }

        var opener = DanmakuPhase.RunAsync(Move);
        var follower = DanmakuPhase.RunAsync(Move);
        DanmakuArenaHost.OnShow = null;
        opening.SetException(fault);
        check(ReferenceEquals(await FailureAsync(opener), fault)
            && ReferenceEquals(await FailureAsync(follower), fault)
            && !moved && !DanmakuArenaHost.IsVisible,
            "opening failure wakes all parallel waiters and prevents their moves");
        check(ReferenceEquals(await FailureAsync(DanmakuPhase.WaitUntilClearAsync(state)), fault),
            "failed stage blocks turn settlement until teardown");
    }

    private static async Task CancelledOpenAsync(CombatManager manager, Action<bool, string> check)
    {
        manager.StartCombat(new State());
        var opening = NewGate();
        var staleMoved = false;
        DanmakuArenaHost.OnShow = () => opening.Task;
        var old = DanmakuPhase.RunAsync(() =>
        {
            staleMoved = true;
            return Task.CompletedTask;
        });
        var follower = DanmakuPhase.RunAsync(() =>
        {
            staleMoved = true;
            return Task.CompletedTask;
        });
        manager.EndCombat();
        await Task.WhenAll(old, follower).WaitAsync(Deadline);
        DanmakuArenaHost.OnShow = null;
        manager.StartCombat(new State());
        var newMove = NewGate();
        var current = DanmakuPhase.RunAsync(() => newMove.Task);
        opening.SetResult();
        await Task.Yield();
        check(!staleMoved && DanmakuArenaHost.IsVisible && DanmakuPhase.IsActive,
            "old opening can return after teardown without affecting the new stage");
        newMove.SetResult();
        await current.WaitAsync(Deadline);
    }

    private static async Task CancelledCloseAsync(CombatManager manager, Action<bool, string> check)
    {
        manager.StartCombat(new State());
        var closing = NewGate();
        DanmakuArenaHost.OnHide = () => closing.Task;
        var old = DanmakuPhase.RunAsync(() => Task.CompletedTask);
        check(!old.IsCompleted, "closing animation gates the last move");
        DanmakuArenaHost.OnHide = null;
        manager.StartCombat(new State());
        await old.WaitAsync(Deadline);

        var newMove = NewGate();
        var next = DanmakuPhase.RunAsync(() => newMove.Task);
        closing.SetResult();
        await Task.Yield();
        check(DanmakuArenaHost.IsVisible && DanmakuPhase.IsActive,
            "old close wait cancels while the next combat opens");
        newMove.SetResult();
        await next.WaitAsync(Deadline);
    }

    private static async Task TailAndEnemyIsolationAsync(CombatManager manager, Action<bool, string> check)
    {
        var old = new State();
        manager.StartCombat(old);
        DanmakuPhase.ArenaLease? staleLease = null;
        await DanmakuPhase.RunAsync(() =>
        {
            staleLease = DanmakuPhase.TryRetainArena();
            return Task.CompletedTask;
        });
        check(staleLease is { IsCurrent: true } && DanmakuPhase.IsActive, "tail lease keeps the old arena active");

        var current = new State();
        manager.StartCombat(current);
        DanmakuPhase.ArenaLease? currentLease = null;
        await DanmakuPhase.RunAsync(() =>
        {
            currentLease = DanmakuPhase.TryRetainArena();
            return Task.CompletedTask;
        });
        var hides = DanmakuArenaHost.HideCount;
        await staleLease!.ReleaseAsync();
        await staleLease.ReleaseAsync();
        check(currentLease is { IsCurrent: true } && DanmakuArenaHost.HideCount == hides,
            "releasing a stale lease twice leaves the new stage intact");
        await currentLease!.ReleaseAsync();
        await currentLease.ReleaseAsync();
        check(DanmakuArenaHost.HideCount == hides + 1 && DanmakuPhase.IsSettled,
            "releasing the current lease twice closes exactly once");

        var oldEnemy = new Creature { CombatState = old };
        var newEnemy = new Creature { CombatState = current };
        var ally = new Creature { CombatState = current };
        DanmakuEnemyTurns.Enter(old, oldEnemy);
        check(!DanmakuEnemyTurns.OthersInProgress(newEnemy), "enemies ignore in-progress moves from a different combat");
        DanmakuEnemyTurns.Enter(current, ally);
        DanmakuEnemyTurns.Leave(old, oldEnemy);
        check(!DanmakuEnemyTurns.InProgress(oldEnemy) && DanmakuEnemyTurns.OthersInProgress(newEnemy),
            "an old enemy's finally leaves the new combat's enemies tracked");
        DanmakuEnemyTurns.Leave(current, ally);
    }

    private static async Task MoveDeadlineAsync(CombatManager manager, Action<bool, string> check)
    {
        var state = new State();
        manager.StartCombat(state);
        DanmakuPhase.ArenaLease? lease = null;
        await DanmakuPhase.RunAsync(() =>
        {
            lease = DanmakuPhase.TryRetainArena();
            return Task.CompletedTask;
        });
        var rawMove = NewGate();
        var rawFinished = NewGate();
        var frames = 0;
        const int frozenFrames = 5000;
        var staleCanAccessArena = true;
        DanmakuDeathHandler.IsAwaitingAllDeathDecision = true;
        DanmakuFrameWait.OnFrame = () =>
        {
            if (++frames == frozenFrames)
                DanmakuDeathHandler.IsAwaitingAllDeathDecision = false;
        };

        try
        {
            var timed = DanmakuPhase.RunAsync(async () =>
            {
                await rawMove.Task;
                staleCanAccessArena = DanmakuPhase.CanAccessArena;
                rawFinished.SetResult();
            });
            var failure = await FailureAsync(timed);
            check(failure is TimeoutException && frames - frozenFrames is >= 2399 and <= 2402
                && !DanmakuArenaHost.IsVisible,
                "an async move joining a retained arena has its own active-time watchdog");
            check(ReferenceEquals(await FailureAsync(DanmakuPhase.WaitUntilClearAsync(state)), failure),
                "move timeout blocks settlement with its original exception");
            rawMove.SetResult();
            await rawFinished.Task.WaitAsync(Deadline);
            check(!staleCanAccessArena, "late timed-out work cannot access the arena");
        }
        finally
        {
            DanmakuFrameWait.OnFrame = null;
            DanmakuDeathHandler.IsAwaitingAllDeathDecision = false;
            manager.EndCombat();
            if (lease != null)
                await lease.ReleaseAsync();
        }
    }

    private static async Task CancelledWithAllDeathVoteAsync(CombatManager manager, Action<bool, string> check)
    {
        manager.StartCombat(new State());
        var move = NewGate();
        var pending = DanmakuPhase.RunAsync(() => move.Task);
        var hides = DanmakuArenaHost.HideCount;
        DanmakuDeathHandler.IsAwaitingAllDeathDecision = true;
        try
        {
            manager.EndCombat();
            await pending.WaitAsync(Deadline);
            check(DanmakuArenaHost.IsVisible && DanmakuArenaHost.HideCount == hides,
                "combat cancellation leaves the arena visible while the all-death vote owns it");
        }
        finally
        {
            DanmakuDeathHandler.IsAwaitingAllDeathDecision = false;
            DanmakuArenaHost.Hide();
            move.SetResult();
        }
    }

    private static TaskCompletionSource NewGate() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static async Task<Exception?> FailureAsync(Task task)
    {
        await Task.WhenAny(task, Task.Delay(Deadline));
        if (!task.IsCompleted)
            throw new InvalidOperationException("Regression task did not complete.");
        try { await task; return null; }
        catch (Exception error) { return error; }
    }
}
