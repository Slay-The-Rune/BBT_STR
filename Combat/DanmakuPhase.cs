using System.Threading;
using System.Threading.Tasks;

namespace BBT_STR.Combat;

/// <summary>
/// 弹幕阶段外壳：伤害 Move 开始时显示战斗框并归中判定点，Move 结束时隐藏。
/// 多怪并行 Move 时共用同一战斗框（引用计数：首次开框、末次关框）。
/// 非首个进入者须等待开框完成，避免在 Appear 动画期间用错坐标桥。
/// </summary>
internal static class DanmakuPhase
{
    private static int _activeCount;

    private static int _hiding;

    private static TaskCompletionSource? _arenaReady;

    internal static bool IsActive => Volatile.Read(ref _activeCount) > 0;

    /// <summary>没有招式占着框，离场动画也播完了。原版结算和快捷键要等到这时。</summary>
    internal static bool IsSettled =>
        Volatile.Read(ref _activeCount) == 0
        && Volatile.Read(ref _hiding) == 0
        && !DanmakuArenaHost.IsVisible;

    /// <summary>这个 Move 还在跑，而且是唯一占用战斗框的。它的 finally 返回后就会播离场。</summary>
    internal static bool WillHideArenaAfterThisMove => Volatile.Read(ref _activeCount) == 1;

    internal static async Task RunAsync(Func<Task> moveBody)
    {
        DanmakuDebugOverride.OnDanmakuPhaseEntering();
        DanmakuSoulColorOverride.OnDanmakuPhaseEntering();
        DanmakuGreenSoulTurn.OnDanmakuPhaseEntering();

        using (DanmakuShortcutSuppression.Begin())
        {
            var becameOuter = Interlocked.Increment(ref _activeCount) == 1;
            if (becameOuter)
                _arenaReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            try
            {
                if (becameOuter)
                {
                    try
                    {
                        await DanmakuCombatPerformance.EnsureFirstDanmakuIntroAsync();
                        if (!DanmakuCombatPerformance.TryConsumeIntroArena())
                            await DanmakuArenaHost.ShowWithSoulAppearAsync();

                        BBT_STR.Achievements.StrAchievementTracker.NotifySoulColorInUse();
                        _arenaReady?.TrySetResult();
                    }
                    catch (Exception ex)
                    {
                        _arenaReady?.TrySetException(ex);
                        throw;
                    }
                }
                else
                {
                    // 等待 outer 建好 TCS 并完成开框（并行 TakeTurn 时后排可能抢先跑 moveBody）。
                    while (_arenaReady == null)
                        await Task.Yield();

                    await _arenaReady.Task;
                }

                await moveBody();
            }
            finally
            {
                await ExitIfLastAsync();
            }
        }
    }

    /// <summary>
    /// 招式本身可以先结束，弹还留在框里。调用方先 <see cref="RetainArena"/>，
    /// 弹消失后再 <see cref="ReleaseArenaAsync"/>，最后一场才会关框。
    /// </summary>
    internal static void RetainArena() => Interlocked.Increment(ref _activeCount);

    internal static Task ReleaseArenaAsync() => ExitIfLastAsync();

    /// <summary>
    /// 等到战斗框、弹幕和灵魂都离场。敌人回合可以先把招式交回去，
    /// 但玩家发牌必须等这一场真正收完，避免手牌已经发完框还在。
    /// 死亡演出或死亡选择开着的时候不计超时，选多久都等。
    /// </summary>
    internal static async Task WaitUntilClearAsync()
    {
        const float timeoutSeconds = 12f;
        var elapsed = 0f;
        while (!IsSettled && elapsed < timeoutSeconds)
        {
            var delta = await DanmakuFrameWait.NextClampedDeltaAsync();
            if (!DanmakuDeathPresentationGate.IsBlocking && !DanmakuDeathHandler.IsAwaitingAllDeathDecision)
                elapsed += delta;
        }
    }

    /// <summary>
    /// 先跑弹幕，等框、弹、灵魂都离场后再做原版结算（加力量、加格挡）。
    /// 并行回合里别的怪还在放弹幕时，结算不会提前跳出来。
    /// </summary>
    internal static async Task RunThenSettleAsync(Func<Task> moveBody, Func<Task> settle)
    {
        await RunAsync(moveBody);
        await WaitUntilClearAsync();
        await settle();
    }

    private static async Task ExitIfLastAsync()
    {
        var left = Interlocked.Decrement(ref _activeCount);
        if (left > 0)
            return;

        if (left < 0)
        {
            Interlocked.Exchange(ref _activeCount, 0);
            return;
        }

        Interlocked.Increment(ref _hiding);
        try
        {
            await HideArenaAsync();
        }
        finally
        {
            Interlocked.Decrement(ref _hiding);
        }
    }

    private static async Task HideArenaAsync()
    {
        var aborted = true;
        try
        {
            await DanmakuFogmogHitSession.WaitBeforeArenaExitAsync();
            aborted = false;
        }
        finally
        {
            try
            {
                DanmakuCombatPerformance.ClearIntroArena();
                ClearSoulSpeedMultipliers();
                // Keep color override active through Reset/ClearFx + disappear so orange
                // builtin (HeartWhite+GmOrange) is restamped and exit does not show redheart.
                var stampOrange = DanmakuOrangeSoulGameplay.IsActive;
                DanmakuYellowSoulGameplay.Reset();
                DanmakuBlueSoulGameplay.Reset();
                DanmakuCyanSoulGameplay.Reset();
                DanmakuOrangeSoulGameplay.Reset();
                DanmakuGreenSoulGameplay.Reset();
                DanmakuInkletSlip.Clear();
                if (stampOrange)
                    StampOrangeSoulsForExit();
                DanmakuInvulnerability.ResetHitDuration();
                if (!aborted)
                    await DanmakuArenaHost.HideWithSoulDisappearAndAwaitAsync();
            }
            finally
            {
                try
                {
                    // 雾菇等待取消／失败时立即收框，不再等待可能已卸载的动画。
                    if (aborted)
                        DanmakuArenaHost.Hide();
                }
                finally
                {
                    DanmakuSoulColorOverride.ClearActive();
                    DanmakuGreenSoulTurn.OnPhaseExited();
                    _arenaReady = null;
                }
            }
        }
    }

    private static void StampOrangeSoulsForExit()
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        foreach (var soul in arena.Souls)
            soul.StampActiveSoulColor();
    }

    private static void ClearSoulSpeedMultipliers()
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        foreach (var soul in arena.Souls)
            soul.ClearStackedSpeedMultiplier();
    }
}
