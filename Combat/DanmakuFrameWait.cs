using Godot;
using MegaCrit.Sts2.Core.Commands;

namespace BBT_STR.Combat;

/// <summary>
/// 弹幕帧时钟：用 idle ProcessFrame 的真实 delta，避免 <see cref="Cmd.Wait"/>(1/60)
/// 在部分环境下被抬到约一物理帧（~33ms）导致动画整体变慢。
/// 时停或蓝魂冲刺冻结帧期间不推进（返回前会等到冻结结束），避免 pattern 时间轴在冻结世界里空转。
/// SpeedX 等加速模组改的是 <see cref="Cmd.Wait"/>；本时钟用未缩放 delta，弹幕保持可躲。
/// </summary>
internal static class DanmakuFrameWait
{
    private const float FallbackDelta = 1f / 60f;

    internal const float MaxDeltaSeconds = 0.05f;

    internal static async Task<float> NextDeltaAsync()
    {
        DanmakuPhase.ThrowIfWorkCancelled();
        while (true)
        {
            while (DanmakuTimeStopController.IsActive || DanmakuBlueSoulGameplay.IsDashFreezeActive)
            {
                await WaitOneProcessFrameAsync();
                DanmakuPhase.ThrowIfWorkCancelled();
            }
            var delta = await WaitOneProcessFrameAsync();
            DanmakuPhase.ThrowIfWorkCancelled();
            // The SOUL may have stopped time earlier on this very signal.
            if (DanmakuTimeStopController.IsActive) continue;
            var scale = DanmakuCyanSoulGameplay.ImpactScale();
            if (scale > 0) return delta * scale;
        }
    }

    internal static async Task<float> NextClampedDeltaAsync()
    {
        var dt = await NextDeltaAsync();
        return dt > MaxDeltaSeconds ? MaxDeltaSeconds : dt;
    }

    internal static async Task<float> NextClampedProcessDeltaAsync() =>
        Math.Min(await WaitOneProcessFrameAsync(), MaxDeltaSeconds);

    internal static async Task WaitSecondsAsync(float seconds)
    {
        if (seconds <= 0f)
            return;

        var elapsed = 0f;
        while (elapsed < seconds)
            elapsed += await NextClampedDeltaAsync();
    }

    private static async Task<float> WaitOneProcessFrameAsync()
    {
        if (Engine.GetMainLoop() is not SceneTree tree)
            return FallbackDelta;

        await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        var root = tree.Root;
        if (root == null || !GodotObject.IsInstanceValid(root))
            return FallbackDelta;

        var delta = (float)root.GetProcessDeltaTime();
        if (delta <= 0f)
            delta = FallbackDelta;

        return DanmakuTimingLock.ToUnscaledDelta(delta);
    }
}
