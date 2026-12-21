using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Patches;

/// <summary>角色、血条、能力和意图共用此入口，战斗状态变化时也会再次调用。</summary>
[HarmonyPatch(typeof(NCreature), nameof(NCreature.ShowHoverTips), typeof(IEnumerable<IHoverTip>))]
internal static class DanmakuCreatureHoverTipPatch
{
    private static readonly bool Supported =
        AccessTools.DeclaredMethod(typeof(NCreature), nameof(NCreature.ShowHoverTips), [typeof(IEnumerable<IHoverTip>)])
            ?.ReturnType == typeof(void)
        && AccessTools.DeclaredMethod(typeof(NCreature), nameof(NCreature.HideHoverTips), [])?.ReturnType == typeof(void);

    private static bool Prepare() => Supported;

    // 保留方向导航的焦点提示。最后一招结束后，尾弹和收框期间仍可能遮住灵魂。
    private static bool Prefix(NCreature __instance) =>
        DanmakuPhase.IsSettled || NControllerManager.Instance?.IsUsingDirectionalNavigation == true
        || !DanmakuPhase.IsCurrentCombat(__instance.Entity.CombatState);

    // 鼠标在开框前已经停在角色上时，不一定会再触发一次悬停。
    internal static void HideExisting()
    {
        if (!Supported || NControllerManager.Instance?.IsUsingDirectionalNavigation == true
            || NCombatRoom.Instance is not { } room)
            return;

        foreach (var creature in room.CreatureNodes.Concat(room.RemovingCreatureNodes))
            creature.HideHoverTips();
    }
}
