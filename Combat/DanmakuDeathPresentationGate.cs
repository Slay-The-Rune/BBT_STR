namespace BBT_STR.Combat;

/// <summary>
/// 弹幕致死演出期间暂停弹场模拟；全员死亡时黑屏保持到决策 UI（M1.5 #31）结束。
/// </summary>
internal static class DanmakuDeathPresentationGate
{
    private static bool _blocking;

    private static TaskCompletionSource<bool>? _releaseTcs;

    internal static bool IsBlocking => _blocking;

    internal static void BeginBlocking()
    {
        if (_blocking)
            return;

        _blocking = true;
        _releaseTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    internal static void EndBlocking()
    {
        if (!_blocking)
            return;

        _blocking = false;
        _releaseTcs?.TrySetResult(true);
        _releaseTcs = null;
    }

    internal static async Task WaitWhileBlockingAsync()
    {
        DanmakuPhase.ThrowIfWorkCancelled();
        while (_blocking || DanmakuTimeStopController.IsActive)
        {
            if (_blocking)
            {
                var tcs = _releaseTcs;
                if (tcs == null)
                {
                    // 与时停共用等待：阻塞标志已清但仍处时停时走帧等待
                    if (DanmakuTimeStopController.IsActive)
                        await DanmakuFrameWait.NextDeltaAsync();
                    else
                        return;
                    continue;
                }

                await tcs.Task.WaitAsync(DanmakuPhase.WorkCancellation);
                DanmakuPhase.ThrowIfWorkCancelled();
                continue;
            }

            // 仅时停：挂起 pattern 时间轴，结束前不继续生成逻辑
            await DanmakuFrameWait.NextDeltaAsync();
        }
    }

    internal static void Reset() => EndBlocking();
}
