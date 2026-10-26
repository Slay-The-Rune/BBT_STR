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

    private static TaskCompletionSource? _arenaReady;

    internal static bool IsActive => Volatile.Read(ref _activeCount) > 0;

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
                if (Interlocked.Decrement(ref _activeCount) == 0)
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
                    await DanmakuArenaHost.HideWithSoulDisappearAndAwaitAsync();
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
