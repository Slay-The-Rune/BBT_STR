using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.ControllerInput;

namespace BBT_STR.Combat;

/// <summary>
/// 弹幕阶段内压制 WASD / 方向键触发的战斗快捷键，避免与判定点移动冲突。
/// </summary>
internal static class DanmakuShortcutSuppression
{
    private static WeakReference<ICombatState>? _holdCombat;

    private static ulong _holdUntilMsec;

    private static readonly StringName[] BlockedActions =
    [
        MegaInput.up,
        MegaInput.down,
        MegaInput.left,
        MegaInput.right,
        MegaInput.viewDrawPile,
        MegaInput.viewDiscardPile,
        MegaInput.viewExhaustPileAndTabRight,
        MegaInput.viewDeckAndTabLeft,
    ];

    internal static void HoldFor(float seconds)
    {
        if (CombatManager.Instance?.DebugOnlyGetState() is not { } combat)
            return;

        if (!HoldsFor(combat))
        {
            _holdCombat = new(combat);
            _holdUntilMsec = 0;
        }
        var until = Time.GetTicksMsec() + (ulong)(Math.Max(0f, seconds) * 1000d);
        if (until > _holdUntilMsec)
            _holdUntilMsec = until;
    }

    internal static bool ShouldSuppress()
    {
        if (CombatManager.Instance is not { IsInProgress: true } manager)
            return false;

        // 招式交回去以后框里还可能留着弹，框没收完之前方向键仍归灵魂。
        return (Time.GetTicksMsec() < _holdUntilMsec && HoldsFor(manager.DebugOnlyGetState()))
            || !DanmakuPhase.IsSettled;
    }

    private static bool HoldsFor(ICombatState? combat) =>
        _holdCombat?.TryGetTarget(out var held) == true && ReferenceEquals(held, combat);

    internal static bool IsSoulMovementKey(Key key) =>
        key is Key.W or Key.A or Key.S or Key.D or Key.Up or Key.Down or Key.Left or Key.Right
            or DanmakuSoul.SlowMoveKey;

    internal static bool ShouldBlockHotkeyInput(InputEvent inputEvent)
    {
        foreach (var action in BlockedActions)
        {
            if (inputEvent.IsActionPressed(action) || inputEvent.IsActionReleased(action))
                return true;
        }

        return false;
    }

}
