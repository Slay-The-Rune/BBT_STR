using System.Reflection;
using System.Threading.Tasks;
using BBT_STR.Events;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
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

[HarmonyPatch]
internal static class MossRoomSaveAndQuitPatch
{
    private static RunState? _savingRun;

    private static bool Prepare() => Sts2PrivateApi.SaveAndQuit != null;

    private static MethodBase? TargetMethod() => Sts2PrivateApi.SaveAndQuit;

    private static bool Prefix(NPauseMenu __instance)
    {
        if (!MossRoomRunState.TryGetSaveAndQuitContext(out var state, out var room))
            return true;

        if (!ReferenceEquals(_savingRun, state))
            TaskHelper.RunSafely(SaveAndCloseToMenuAsync(__instance, state, room));
        return false;
    }

    private static async Task SaveAndCloseToMenuAsync(NPauseMenu menu, RunState state, EventRoom room)
    {
        _savingRun = state;
        var menuClosed = false;
        void OnVisibilityChanged() => menuClosed |= !menu.IsVisibleInTree();
        void OnTreeExiting() => menuClosed = true;

        menu.VisibilityChanged += OnVisibilityChanged;
        menu.TreeExiting += OnTreeExiting;
        try
        {
            var saved = await MossRoomRunState.TrySaveMossRoomBeforeQuitAsync(state, room);
            if (menuClosed || !GodotObject.IsInstanceValid(menu) || !menu.IsVisibleInTree()
                || !MossRoomRunState.TryGetSaveAndQuitContext(out var current, out var currentRoom)
                || !ReferenceEquals(current, state) || !ReferenceEquals(currentRoom, room))
                return;

            if (saved)
                await Sts2PrivateApi.ClosePauseMenuAsync(menu);
            else if (NModalContainer.Instance is { } modals)
            {
                var popup = NErrorPopup.Create(
                    new LocString("events", "BBT_STR_EVENT_MOSS_ROOM.saveFailed.title"),
                    new LocString("events", "BBT_STR_EVENT_MOSS_ROOM.saveFailed.description"),
                    null,
                    showReportBugButton: false);
                if (popup != null)
                    modals.Add(popup);
            }
        }
        finally
        {
            if (GodotObject.IsInstanceValid(menu))
            {
                menu.VisibilityChanged -= OnVisibilityChanged;
                menu.TreeExiting -= OnTreeExiting;
            }
            if (ReferenceEquals(_savingRun, state))
                _savingRun = null;
        }
    }
}
