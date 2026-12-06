using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using BBT_STR.Compatibility;
using BBT_STR.Events;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.PauseMenu;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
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
    private static bool _saveInProgress;
    private static bool Prepare() => PauseMenuApi.SaveAndQuit != null && PauseMenuApi.CloseToMenu != null;
    private static MethodBase TargetMethod() => PauseMenuApi.SaveAndQuit!;

    private static bool Prefix(NPauseMenu __instance)
    {
        var state = RunManager.Instance.DebugOnlyGetState();
        if (state?.CurrentRoom is not EventRoom room || !MossRoomRunState.RequiresMossRoomSave(state, room))
            return true;

        if (!_saveInProgress)
        {
            _saveInProgress = true;
            TaskHelper.RunSafely(SaveAndCloseToMenuAsync(__instance, state, room));
        }
        return false;
    }

    private static async Task SaveAndCloseToMenuAsync(NPauseMenu menu, RunState state, EventRoom room)
    {
        try
        {
            var saved = await MossRoomRunState.TrySaveMossRoomBeforeQuitAsync(state, room);
            if (!GodotObject.IsInstanceValid(menu)
                || NCapstoneContainer.Instance?.CurrentCapstoneScreen is not NCapstoneSubmenuStack stack
                || !ReferenceEquals(stack.Stack.Peek(), menu)
                || !ActiveScreenContext.Instance.IsCurrent(stack)
                || !MossRoomRunState.RequiresMossRoomSave(state, room))
                return;

            if (saved)
            {
                await PauseMenuApi.CloseToMenuAsync(menu);
            }
            else if (NModalContainer.Instance is { OpenModal: null } modal)
            {
                var popup = CreateSaveFailedPopup();
                if (popup != null)
                    modal.Add(popup);
            }
        }
        finally
        {
            _saveInProgress = false;
        }
    }

    private static NErrorPopup? CreateSaveFailedPopup()
    {
        // These strings ship in the DLL even when the installed PCK predates this patch.
        var language = LocManager.Instance?.Language ?? "eng";
        var assembly = typeof(MossRoomSaveAndQuitPatch).Assembly;
        using var resource = assembly.GetManifestResourceStream($"BBT_STR/localization/events.{language}.json")
            ?? assembly.GetManifestResourceStream("BBT_STR/localization/events.eng.json")!;
        using var strings = JsonDocument.Parse(resource);
        var title = strings.RootElement.GetProperty("BBT_STR_EVENT_MOSS_ROOM.save_failed.title").GetString()!;
        var body = strings.RootElement.GetProperty("BBT_STR_EVENT_MOSS_ROOM.save_failed.body").GetString()!;
        return NErrorPopup.Create(title, body, showReportBugButton: false);
    }

}
