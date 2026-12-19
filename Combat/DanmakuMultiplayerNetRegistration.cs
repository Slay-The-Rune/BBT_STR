using BBT_STR.Relics;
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
        RitsuLibFramework.SubscribeLifecycle<RunLoadedEvent>(_ => EnsureHandlersRegistered(), replayCurrentState: false);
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
        if (DanmakuBulletResolveAction.UsesActionQueue)
            DanmakuBulletResolveAction.EnsureActionHook();

        DanmakuTurnSettlementSync.EnsureNetHandlerRegistered();
        DanmakuSoulPositionSync.EnsureNetHandlerRegistered();
        DanmakuTunnelerAimSync.EnsureNetHandlerRegistered();
        DanmakuBowlbugImpactSync.EnsureNetHandlerRegistered();
        DanmakuKinSync.EnsureNetHandlerRegistered();
        HunterKillerSync.EnsureNetHandlerRegistered();
        DanmakuDeathDecisionVoteSync.EnsureNetHandlersRegistered();
        DanmakuTimeStopController.EnsureNetHandlerRegistered();
        DanmakuShrinkFractionSync.EnsureNetHandlerRegistered();
        DanmakuSoulColorOverride.EnsureNetHandlerRegistered();
        DanmakuGreenSoulGameplay.EnsureNetHandlerRegistered();
        CdBagelPayoutSync.EnsureNetHandlerRegistered();
    }

    internal static void ClearHandlerBindings()
    {
        DanmakuPhase.CancelCurrentCombat();
        DanmakuNetworkPhase.End();
        DanmakuBulletResolveAction.ClearQueueBinding();
        DanmakuTurnSettlementSync.ClearNetHandlerBinding();
        DanmakuSoulPositionSync.ClearNetHandlerBinding();
        DanmakuTunnelerAimSync.ClearNetHandlerBinding();
        DanmakuBowlbugImpactSync.ClearNetHandlerBinding();
        DanmakuKinSync.ClearNetHandlerBinding();
        HunterKillerSync.ClearNetHandlerBinding();
        DanmakuDeathDecisionVoteSync.ClearNetHandlerBinding();
        DanmakuTimeStopController.ClearNetHandlerBinding();
        DanmakuShrinkFractionSync.ClearNetHandlerBinding();
        DanmakuSoulColorOverride.ClearNetHandlerBinding();
        DanmakuGreenSoulGameplay.ClearNetHandlerBinding();
        CdBagelPayoutSync.ClearNetHandlerBinding();
    }
}
