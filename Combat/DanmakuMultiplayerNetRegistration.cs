using HarmonyLib;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib;
using STS2RitsuLib.Data;

namespace BBT_STR.Combat;

/// <summary>
/// 在 Run 启动时注册弹幕相关 <see cref="MegaCrit.Sts2.Core.Multiplayer.Serialization.INetMessage"/> 处理器，
/// 避免 NetService 实例切换后主机/客户端漏注册。
/// </summary>
internal static class DanmakuMultiplayerNetRegistration
{
    internal static void RegisterLifecycle()
    {
        RitsuLibFramework.SubscribeLifecycle<RunStartedEvent>(_ => EnsureHandlersRegistered(), replayCurrentState: true);
        RitsuLibFramework.SubscribeLifecycle<RunEndedEvent>(
            _ =>
            {
                if (DanmakuDeathSource.IsPrematureRunEndedEvent())
                    return;

                ClearHandlerBindings();
            },
            replayCurrentState: false);
    }

    internal static void EnsureHandlersRegistered()
    {
        DanmakuBulletResolveAction.EnsureActionHook();
        DanmakuSoulPositionSync.EnsureNetHandlerRegistered();
        DanmakuDeathDecisionVoteSync.EnsureNetHandlersRegistered();
        DanmakuTimeStopController.EnsureNetHandlerRegistered();
        DanmakuShrinkFractionSync.EnsureNetHandlerRegistered();
        DanmakuSoulColorOverride.EnsureNetHandlerRegistered();
        DanmakuGreenSoulGameplay.EnsureNetHandlerRegistered();
    }

    internal static void ClearHandlerBindings()
    {
        DanmakuBulletResolveAction.UnhookActionQueue();
        DanmakuSoulPositionSync.ClearNetHandlerBinding();
        DanmakuDeathDecisionVoteSync.ClearNetHandlerBinding();
        DanmakuTimeStopController.ClearNetHandlerBinding();
        DanmakuShrinkFractionSync.ClearNetHandlerBinding();
        DanmakuSoulColorOverride.ClearNetHandlerBinding();
        DanmakuGreenSoulGameplay.ClearNetHandlerBinding();
    }
}

[HarmonyPatch(typeof(RunManager), nameof(RunManager.CleanUp))]
internal static class DanmakuRunCleanupPatch
{
    private static void Prefix()
    {
        DanmakuDeathHandler.CancelForRunExit();
        DanmakuMultiplayerNetRegistration.ClearHandlerBindings();
    }
}
