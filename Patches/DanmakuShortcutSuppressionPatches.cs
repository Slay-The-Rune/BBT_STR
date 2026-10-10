using BBT_STR.Combat;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.CommonUi;

namespace BBT_STR.Patches;

/// <summary>
/// 弹幕敌人 Move 期间阻止 WASD / 方向键被转成战斗快捷键。
/// </summary>
[HarmonyPatch(typeof(NInputManager), "_UnhandledKeyInput")]
internal static class DanmakuShortcutSuppressionKeyboardPatch
{
    [HarmonyPrefix]
    private static bool Prefix(InputEvent inputEvent)
    {
        if (!DanmakuShortcutSuppression.ShouldSuppress())
            return true;

        if (inputEvent is InputEventKey { Keycode: var key } && DanmakuShortcutSuppression.IsSoulMovementKey(key))
            return false;

        return true;
    }
}

[HarmonyPatch(typeof(NHotkeyManager), nameof(NHotkeyManager._UnhandledInput))]
internal static class DanmakuShortcutSuppressionHotkeyPatch
{
    [HarmonyPrefix]
    private static bool Prefix(InputEvent inputEvent)
    {
        if (!DanmakuShortcutSuppression.ShouldSuppress())
            return true;

        if (DanmakuShortcutSuppression.ShouldBlockHotkeyInput(inputEvent))
            return false;

        return true;
    }
}

/// <summary>
/// 方向键会在 <c>_UnhandledInput</c> 之前被界面焦点吃掉，从而选中顶栏。
/// 在更早的 <c>_Input</c> 里直接吞掉。
/// </summary>
[HarmonyPatch(typeof(NGame), nameof(NGame._Input))]
internal static class DanmakuShortcutSuppressionGameInputPatch
{
    [HarmonyPrefix]
    private static void Prefix(InputEvent inputEvent)
    {
        if (!DanmakuShortcutSuppression.ShouldSuppress())
            return;

        if (inputEvent is not InputEventKey { Keycode: var key } || !DanmakuShortcutSuppression.IsSoulMovementKey(key))
            return;

        NGame.Instance?.GetViewport()?.SetInputAsHandled();
    }
}

/// <summary>意图演出约 0.4 秒，发生在弹幕 Move 之前。这段也别把快捷键交回原版。</summary>
[HarmonyPatch(typeof(NCreature), nameof(NCreature.PerformIntent))]
internal static class DanmakuShortcutSuppressionIntentPatch
{
    [HarmonyPrefix]
    private static void Prefix(NCreature __instance)
    {
        if (DanmakuMonsterKinds.IsDanmakuMonster(__instance.Entity?.Monster))
            DanmakuShortcutSuppression.HoldFor(0.5f);
    }
}
