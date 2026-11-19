using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Rooms;

namespace BBT_STR.Combat;

/// <summary>
/// 弹幕战死亡演出期间拦截原版 Game Over；弹幕伤害深度用于伤害结算竞态。
/// </summary>
internal static class DanmakuDeathSource
{
    private static bool _combatEndedHooked;

    private static int _activeDanmakuDamageDepth;
    private static uint _damageGeneration;

    internal static void Register()
    {
        if (_combatEndedHooked)
            return;

        CombatManager.Instance!.CombatEnded += OnCombatEnded;
        _combatEndedHooked = true;
    }

    internal static void Clear()
    {
        _damageGeneration++;
        _activeDanmakuDamageDepth = 0;
    }

    internal static bool IsApplyingDanmakuDamage => _activeDanmakuDamageDepth > 0;

    internal static uint BeginDanmakuDamage()
    {
        _activeDanmakuDamageDepth++;
        return _damageGeneration;
    }

    internal static void EndDanmakuDamage(uint generation)
    {
        // An old asynchronous hit may finish after the next combat has begun.
        if (generation == _damageGeneration && _activeDanmakuDamageDepth > 0)
            _activeDanmakuDamageDepth--;
    }

    /// <summary>
    /// 决策 / 碎裂演出进行中，或弹幕伤害正在结算致死时，拦截原版 Game Over。
    /// </summary>
    internal static bool ShouldSuppressVanillaGameOver() =>
        !DanmakuDeathGraceController.IsFinalizingVanillaLoss
        && (DanmakuDeathPresentationGate.IsBlocking
            || DanmakuDeathHandler.IsAwaitingAllDeathDecision
            || (DanmakuVanillaAudioGate.IsDanmakuCombat() && IsApplyingDanmakuDamage));

    /// <summary>
    /// 全员死亡时原版仍会调用 <c>RunManager.OnEnded</c>。本模组 Prefix 会跳过原方法，
    /// 但 RitsuLib 的 Postfix 仍会发布 <c>RunEndedEvent</c>。此时局并未真正结束。
    /// </summary>
    internal static bool IsPrematureRunEndedEvent() => ShouldSuppressVanillaGameOver();

    private static void OnCombatEnded(CombatRoom _) => Clear();
}
