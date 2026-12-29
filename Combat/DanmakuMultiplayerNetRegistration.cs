using BBT_STR.Relics;

namespace BBT_STR.Combat;

/// <summary>
/// 在 Run 启动时注册弹幕相关 <see cref="MegaCrit.Sts2.Core.Multiplayer.Serialization.INetMessage"/> 处理器，
/// 避免 NetService 实例切换后主机/客户端漏注册。
/// </summary>
internal static class DanmakuMultiplayerNetRegistration
{
    internal static void EnsureHandlersRegistered()
    {
        if (DanmakuBulletResolveAction.UsesActionQueue)
            DanmakuBulletResolveAction.EnsureActionHook();

        DanmakuTurnSettlementSync.EnsureNetHandlerRegistered();
        DanmakuSoulPositionSync.EnsureNetHandlerRegistered();
        DanmakuTunnelerAimSync.EnsureNetHandlerRegistered();
        DanmakuBowlbugImpactSync.EnsureNetHandlerRegistered();
        DanmakuKinSync.EnsureNetHandlerRegistered();
        DanmakuSculptureSync.EnsureNetHandlerRegistered();
        BoxingSync.Bind();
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
        DanmakuSculptureSync.ClearNetHandlerBinding();
        BoxingSync.Clear();
        DanmakuDeathDecisionVoteSync.ClearNetHandlerBinding();
        DanmakuTimeStopController.ClearNetHandlerBinding();
        DanmakuShrinkFractionSync.ClearNetHandlerBinding();
        DanmakuSoulColorOverride.ClearNetHandlerBinding();
        DanmakuGreenSoulGameplay.ClearNetHandlerBinding();
        CdBagelPayoutSync.ClearNetHandlerBinding();
    }
}
