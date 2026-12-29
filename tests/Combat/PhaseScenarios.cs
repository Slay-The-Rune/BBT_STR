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
            await SharedLayoutAsync(manager, check);
            await CancelledLayoutAsync(manager, check);
            await DelayedTailCloseLayoutAsync(manager, check);
            await DebugLayoutSnapshotAsync(manager, check);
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

        await TraversalDeadlineAsync(manager, check);
        await MoveDeadlineAsync(manager, check, DanmakuArenaOpenConfig.Default, 2400);
        await MoveDeadlineAsync(manager, check, new() { MoveTimeoutSeconds = 150f }, 3000);
    }

    private static async Task TraversalDeadlineAsync(CombatManager manager, Action<bool, string> check)
    {
        foreach (var cancel in new[] { false, true })
        {
            var state = new State();
            manager.StartCombat(state);
            var leave = NewGate();
            var frame = new TaskCompletionSource<float>(TaskCreationOptions.RunContinuationsAsynchronously);
            var ticks = 0;
            DanmakuFrameWait.NextFrame = () => ++ticks <= 6000 ? Task.FromResult(0.05f) : frame.Task;
            try
            {
                var move = DanmakuPhase.RunAsync(() => leave.Task,
                    new() { Layout = DanmakuArenaLayout.Celeste, SoulColor = DanmakuSoulColor.Blue });
                check(ticks > 6000 && !move.IsCompleted && DanmakuArenaHost.IsVisible,
                    "the map remains interactive after five minutes of active traversal");
                if (cancel)
                    manager.EndCombat();
                else
                    leave.SetResult();
                await move.WaitAsync(Deadline);
                check(!DanmakuPhase.IsActive && !DanmakuArenaHost.IsVisible,
                    cancel ? "combat cancellation still closes traversal" : "the exit closes a long traversal");
            }
            finally
            {
                DanmakuFrameWait.NextFrame = null;
                manager.EndCombat();
                leave.TrySetResult();
                frame.TrySetResult(0.05f);
            }
        }
    }

    private static async Task SharedLayoutAsync(CombatManager manager, Action<bool, string> check)
    {
        manager.StartCombat(new State());
        var intro = NewGate();
        var opening = NewGate();
        var showStarted = NewGate();
        var move = NewGate();
        var firstConfig = DanmakuArenaOpenConfig.Custom(new(720, 120), allowThinHeight: true);
        var secondConfig = DanmakuArenaOpenConfig.Custom(new(864, 576), layoutOffset: new(0, 64))
            with { SoulColor = DanmakuSoulColor.Orange, OrangeMode = DanmakuOrangeMode.FreeFlight, OrangeParameter = -16 };
        DanmakuCombatPerformance.OnIntro = () => intro.Task;
        DanmakuArenaHost.OnShow = () => { showStarted.SetResult(); return opening.Task; };
        async Task Move()
        {
            check(ReferenceEquals(DanmakuPhase.WorkOpenConfig, firstConfig), "并行请求共享首个进入者选定的布局。");
            await move.Task;
        }
        var first = DanmakuPhase.RunAsync(Move, firstConfig);
        var second = DanmakuPhase.RunAsync(Move, secondConfig);
        DanmakuCombatPerformance.OnIntro = null;
        intro.SetResult();
        await showStarted.Task.WaitAsync(Deadline);
        check(ReferenceEquals(DanmakuArenaHost.AppliedLayout, firstConfig)
            && DanmakuArenaHost.Scene.OuterSize == firstConfig.OuterSize
            && DanmakuArenaHost.Scene.Thin && !DanmakuOrangeSoulGameplay.FreeFlight
            && DanmakuSoulColorOverride.Active == null, "后到请求不能覆盖正在开启的布局或魂模式。");
        DanmakuArenaHost.OnShow = null;
        opening.SetResult();
        await Task.Yield();
        var late = DanmakuPhase.RunAsync(async () =>
        {
            check(!DanmakuPhase.TryTransitionToOrange(), "加入者不能借框转场替换已选布局。");
            await Move();
        }, secondConfig);
        check(ReferenceEquals(DanmakuArenaHost.AppliedLayout, firstConfig), "晚加入者不能替换已应用的布局。");
        move.SetResult();
        await Task.WhenAll(first, second, late).WaitAsync(Deadline);
        await DanmakuPhase.RunAsync(() =>
        {
            check(DanmakuPhase.TryTransitionToOrange()
                && DanmakuPhase.WorkOpenConfig?.Layout == DanmakuArenaLayout.Orange,
                "开启者可以推进所属阶段的教学转场，并记录转场后的配置。");
            DanmakuArenaOpenLayout.Apply(DanmakuArenaHost.Scene, DanmakuPhase.WorkOpenConfig!);
            check(DanmakuArenaHost.Scene.OrangeFrame && DanmakuOrangeSoulGameplay.IsActive,
                "教学转场使用阶段选定的橙魂扁框。");
            return Task.CompletedTask;
        }, firstConfig);
        await DanmakuPhase.RunAsync(() =>
        {
            CheckDefaultLayout(check, "下一阶段恢复默认布局，不消费残留请求。");
            return Task.CompletedTask;
        });
    }

    private static DanmakuArenaOpenConfig FlightLayout =>
        DanmakuArenaOpenConfig.Custom(new(864, 576), layoutOffset: new(24, 64)) with
        { SoulColor = DanmakuSoulColor.Orange, OrangeMode = DanmakuOrangeMode.FreeFlight, OrangeParameter = -16 };

    private static DanmakuArenaOpenConfig DiveLayout =>
        DanmakuArenaOpenConfig.Custom(new(800, 600), layoutOffset: new(-12, 32)) with
        { SoulColor = DanmakuSoulColor.Orange, OrangeMode = DanmakuOrangeMode.Dive, OrangeParameter = 60 };

    private static bool IsFlightLayout() => DanmakuArenaHost.Scene.OuterSize == FlightLayout.OuterSize
        && DanmakuArenaHost.Scene.Offset == FlightLayout.LayoutOffset
        && !DanmakuArenaHost.Scene.OrangeFrame && DanmakuOrangeSoulGameplay.FreeFlight
        && !DanmakuOrangeSoulGameplay.Dive && DanmakuOrangeSoulGameplay.Parameter == -16
        && DanmakuSoulColorOverride.Active == DanmakuSoulColor.Orange;

    private static void CheckDefaultLayout(Action<bool, string> check, string message) =>
        check(DanmakuArenaHost.Scene.OuterSize == new Godot.Vector2(320, 320)
            && DanmakuArenaHost.Scene.Offset == Godot.Vector2.Zero && !DanmakuArenaHost.Scene.OrangeFrame
            && !DanmakuOrangeSoulGameplay.FreeFlight && !DanmakuOrangeSoulGameplay.Dive
            && DanmakuSoulColorOverride.Active == null, message);

    private static async Task CancelledLayoutAsync(CombatManager manager, Action<bool, string> check)
    {
        foreach (var duringOpening in new[] { true, false })
        {
            manager.StartCombat(new State());
            var blocked = NewGate();
            var lateExit = NewGate();
            var staleWrite = true;
            async Task ExitLate()
            {
                try { await blocked.Task; }
                finally
                {
                    staleWrite = DanmakuPhase.TryUpdateArenaState(() =>
                    {
                        DanmakuArenaOpenLayout.Apply(DanmakuArenaHost.Scene, DiveLayout);
                        DanmakuArenaOpenSetup.Activate(DiveLayout);
                    });
                    lateExit.SetResult();
                }
            }
            DanmakuArenaHost.OnShow = duringOpening ? ExitLate : null;
            var old = DanmakuPhase.RunAsync(duringOpening ? () => Task.CompletedTask : ExitLate, DiveLayout);
            check(DanmakuOrangeSoulGameplay.Dive && DanmakuArenaHost.Scene.Offset == DiveLayout.LayoutOffset,
                "取消前的阶段持有自己的自定义布局和俯冲模式。");
            DanmakuPhase.CancelCurrentCombat();
            await old.WaitAsync(Deadline);
            check(!DanmakuOrangeSoulGameplay.Dive && !DanmakuOrangeSoulGameplay.FreeFlight
                && DanmakuSoulColorOverride.Active == null, "取消会归还阶段持有的临时魂模式。");
            DanmakuArenaHost.OnShow = null;
            var nextMove = NewGate();
            // 同一战斗取消后立即创建新阶段，复用同一替身场地。
            var next = DanmakuPhase.RunAsync(() => nextMove.Task, FlightLayout);
            blocked.SetResult();
            await lateExit.Task.WaitAsync(Deadline);
            check(!staleWrite && IsFlightLayout(), duringOpening
                ? "已取消的开场不能向后继阶段写入尺寸、偏移或魂模式。"
                : "已取消招式的 finally 不能向后继阶段写入尺寸、偏移或魂模式。");
            nextMove.SetResult();
            await next.WaitAsync(Deadline);
            manager.StartCombat(new State());
            await DanmakuPhase.RunAsync(() =>
            {
                CheckDefaultLayout(check, "下一场战斗恢复默认尺寸、偏移和魂模式。");
                return Task.CompletedTask;
            });
        }
    }

    private static async Task DelayedTailCloseLayoutAsync(CombatManager manager, Action<bool, string> check)
    {
        manager.StartCombat(new State());
        DanmakuPhase.ArenaLease? lease = null;
        await DanmakuPhase.RunAsync(() =>
        {
            lease = DanmakuPhase.TryRetainArena();
            return Task.CompletedTask;
        }, DiveLayout);
        var close = NewGate();
        var exited = NewGate();
        var staleAccess = true;
        DanmakuArenaHost.OnHide = async () =>
        {
            await close.Task;
            staleAccess = DanmakuPhase.CanAccessArena;
            if (staleAccess)
            {
                DanmakuArenaOpenLayout.Apply(DanmakuArenaHost.Scene, DiveLayout);
                DanmakuArenaOpenSetup.Activate(DiveLayout);
            }
            exited.SetResult();
        };
        var oldClose = lease!.ReleaseAsync();
        DanmakuPhase.CancelCurrentCombat();
        await oldClose.WaitAsync(Deadline);
        DanmakuArenaHost.OnHide = null;
        var hold = NewGate();
        var next = DanmakuPhase.RunAsync(() => hold.Task, FlightLayout);
        close.SetResult();
        await exited.Task.WaitAsync(Deadline);
        await lease.ReleaseAsync();
        check(!staleAccess && IsFlightLayout(), "延迟的尾弹退场保留旧阶段身份，不能改写后继阶段。");
        hold.SetResult();
        await next.WaitAsync(Deadline);
    }

    private static async Task DebugLayoutSnapshotAsync(CombatManager manager, Action<bool, string> check)
    {
        manager.StartCombat(new State());
        DanmakuDebugOverride.Pending = (62, 1);
        var hold = NewGate();
        var first = DanmakuPhase.RunAsync(() => hold.Task);
        check(DanmakuOrangeSoulGameplay.FreeFlight && DanmakuArenaHost.Scene.Offset == new Godot.Vector2(0, 64),
            "借用的敲钟招式在开框前确定闭合框配置。");
        DanmakuDebugOverride.Pending = (64, 0);
        var second = DanmakuPhase.RunAsync(() => hold.Task);
        check(DanmakuOrangeSoulGameplay.FreeFlight && !DanmakuOrangeSoulGameplay.Dive
            && DanmakuArenaHost.Scene.Offset == new Godot.Vector2(0, 64),
            "并行调试覆盖不能替换开启者已经捕获的配置。");
        hold.SetResult();
        await Task.WhenAll(first, second).WaitAsync(Deadline);
        await DanmakuPhase.RunAsync(() =>
        {
            CheckDefaultLayout(check, "已消费的并行覆盖不会给下一阶段遗留布局或魂模式。");
            return Task.CompletedTask;
        });
        DanmakuDebugOverride.Pending = (64, 0);
        await DanmakuPhase.RunAsync(() =>
        {
            check(DanmakuOrangeSoulGameplay.Dive && !DanmakuOrangeSoulGameplay.FreeFlight
                && DanmakuArenaHost.Scene.OuterSize == new Godot.Vector2(864, 576),
                "借用的碾碎招式以阶段持有的俯冲模式和闭合框尺寸入场。");
            return Task.CompletedTask;
        });
        DanmakuDebugOverride.Pending = (28, 1);
        DanmakuSoulColorOverride.Active = DanmakuSoulColor.Green;
        await DanmakuPhase.RunAsync(() =>
        {
            check(DanmakuSoulColorOverride.Active == DanmakuSoulColor.Green,
                "既有调试强制魂色优先于调用方默认魂色。");
            return Task.CompletedTask;
        }, new() { Layout = DanmakuArenaLayout.Celeste, SoulColor = DanmakuSoulColor.Blue });
        await DanmakuPhase.RunAsync(() =>
        {
            check(DanmakuArenaHost.Scene.OrangeFrame && !DanmakuOrangeSoulGameplay.Dive,
                "滚屏橙魂阶段使用选定的扁框。");
            return Task.CompletedTask;
        }, new() { SoulColor = DanmakuSoulColor.Orange });
        var clamped = DanmakuArenaOpenConfig.Custom(new(864, 576), layoutOffset: new(0, 500))
            with { ClampVerticalOffset = true };
        await DanmakuPhase.RunAsync(() =>
        {
            check(DanmakuArenaHost.Scene.Offset.Y == 100,
                "选定的闭合框偏移沿用场地已有的竖直限幅。");
            return Task.CompletedTask;
        }, clamped);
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
        }, DiveLayout);
        check(staleLease is { IsCurrent: true } && DanmakuPhase.IsActive, "tail lease keeps the old arena active");

        var current = new State();
        manager.StartCombat(current);
        DanmakuPhase.ArenaLease? currentLease = null;
        await DanmakuPhase.RunAsync(() =>
        {
            currentLease = DanmakuPhase.TryRetainArena();
            return Task.CompletedTask;
        }, FlightLayout);
        var hides = DanmakuArenaHost.HideCount;
        await staleLease!.ReleaseAsync();
        await staleLease.ReleaseAsync();
        check(currentLease is { IsCurrent: true } && DanmakuArenaHost.HideCount == hides && IsFlightLayout(),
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

    private static async Task MoveDeadlineAsync(CombatManager manager, Action<bool, string> check,
        DanmakuArenaOpenConfig config, int expectedFrames)
    {
        var state = new State();
        manager.StartCombat(state);
        DanmakuPhase.ArenaLease? lease = null;
        await DanmakuPhase.RunAsync(() =>
        {
            lease = DanmakuPhase.TryRetainArena();
            return Task.CompletedTask;
        }, config);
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
            check(failure is TimeoutException && Math.Abs(frames - frozenFrames - expectedFrames) <= 2
                && !DanmakuArenaHost.IsVisible,
                $"a retained arena enforces its {expectedFrames / 20}s active-time deadline");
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
