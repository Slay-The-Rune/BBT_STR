using System.Threading.Tasks;
using BBT_STR.Events;
using HarmonyLib;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.PauseMenu;
using MegaCrit.Sts2.Core.Odds;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Patches;

[HarmonyPatch(typeof(UnknownMapPointOdds), nameof(UnknownMapPointOdds.Roll))]
internal static class MossRoomEventForceEventRollPatch
{
    private static void Postfix(IRunState runState, ref RoomType __result)
    {
        if (!MossRoomEventTrigger.ShouldForceMossEvent(runState))
            return;

        __result = RoomType.Event;
    }
}

[HarmonyPatch(typeof(Hook), nameof(Hook.ModifyNextEvent))]
internal static class MossRoomEventModifyNextEventPatch
{
    private static void Postfix(IRunState runState, ref EventModel __result)
    {
        if (!MossRoomEventTrigger.ShouldForceMossEvent(runState))
            return;

        __result = MossRoomEventTrigger.ResolveForcedEvent(runState);
    }
}

[HarmonyPatch(typeof(EventSynchronizer), nameof(EventSynchronizer.BeginEvent))]
internal static class MossEggTreeEventSwapPatch
{
    private static void Prefix(ref EventModel canonicalEvent)
    {
        if (canonicalEvent.Id != ModelDb.GetId<MossRoom>())
            return;

        var runState = RunManager.Instance.DebugOnlyGetState();
        if (runState is null || !MossRoomRunState.ShouldShowEggTree(runState))
            return;

        canonicalEvent = ModelDb.Event<MossEggTree>();
    }
}

[HarmonyPatch(typeof(NPauseMenu), "OnSaveAndQuitButtonPressed")]
internal static class MossRoomSaveAndQuitPatch
{
    private static bool Prefix(NPauseMenu __instance, NButton _)
    {
        TaskHelper.RunSafely(SaveAndCloseToMenuAsync(__instance));
        return false;
    }

    private static async Task SaveAndCloseToMenuAsync(NPauseMenu menu)
    {
        await MossRoomRunState.TrySaveMossRoomBeforeQuitAsync();
        await CloseToMenuAsync(menu);
    }

    private static Task CloseToMenuAsync(NPauseMenu menu) =>
        (Task)AccessTools.Method(typeof(NPauseMenu), "CloseToMenu").Invoke(menu, null)!;
}
