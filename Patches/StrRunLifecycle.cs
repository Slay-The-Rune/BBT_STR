using System.Reflection;
using BBT_STR.Achievements;
using BBT_STR.Combat;
using BBT_STR.Equipments;
using BBT_STR.Events;
using HarmonyLib;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Managers;

namespace BBT_STR.Patches;

/// <summary>One set of bindings per live state. A saved exit or a retry detaches without recording a loss.</summary>
internal static class StrRunLifecycle
{
    private static RunState? _active;
    internal static bool Attached => _active != null;

    internal static void Attach(RunManager manager, bool loaded)
    {
        if (manager.HasRunEnded || manager.DebugOnlyGetState() is not { } run)
            return;

        // Also called before Launch unbuffers incoming messages. Each binding owns
        // the service instance it registered with and can safely rebind here.
        if (_active != null && !ReferenceEquals(_active, run))
            Detach();
        DanmakuMultiplayerNetRegistration.EnsureHandlersRegistered();
        if (ReferenceEquals(_active, run))
            return;

        _active = run;
        DanmakuTutorialState.HydrateFromActiveRun();
        SoulEquipmentRunState.EnsureSequence(run);
        if (manager.NetService.Type == NetGameType.Replay)
            return;

        if (loaded)
            StrAchievementTracker.OnRunLoaded();
        else
            StrAchievementTracker.OnNewRun();
    }

    internal static void Complete(RunManager manager, bool victory)
    {
        if (_active == null || !ReferenceEquals(_active, manager.DebugOnlyGetState()) || !manager.HasRunEnded)
            return;

        try
        {
            if (manager.NetService.Type != NetGameType.Replay)
                StrAchievementTracker.OnRunEnded(victory);
        }
        finally
        {
            Detach();
        }
    }

    internal static void Detach()
    {
        _active = null;
        DanmakuMultiplayerNetRegistration.ClearHandlerBindings();
        DanmakuTutorialState.OnRunEndedClear();
        DanmakuDeathSource.Clear();
    }
}

[HarmonyPatch]
internal static class StrRunSetupPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        // Launch also covers compatible builds without one of the private initializers.
        yield return AccessTools.Method(typeof(RunManager), nameof(RunManager.Launch), Type.EmptyTypes);
        if (AccessTools.DeclaredMethod(typeof(RunManager), "InitializeNewRun", Type.EmptyTypes)
            is { ReturnType: var newType } start && newType == typeof(void))
            yield return start;
        if (AccessTools.DeclaredMethod(typeof(RunManager), "InitializeSavedRun", [typeof(SerializableRun)])
            is { ReturnType: var loadType } load && loadType == typeof(void))
            yield return load;
    }

    private static void Prefix(RunManager __instance, MethodBase __originalMethod)
    {
        if (__originalMethod.Name == nameof(RunManager.Launch))
            StrRunLifecycle.Attach(__instance, loaded: true);
    }

    [HarmonyPriority(Priority.Last)]
    private static void Postfix(RunManager __instance, MethodBase __originalMethod, bool __runOriginal)
    {
        if (__runOriginal && __originalMethod.Name != nameof(RunManager.Launch))
            StrRunLifecycle.Attach(__instance, loaded: __originalMethod.Name == "InitializeSavedRun");
    }
}

[HarmonyPatch(typeof(RunManager), nameof(RunManager.OnEnded), typeof(bool))]
internal static class StrRunEndPatch
{
    private static void Postfix(RunManager __instance, bool __0, bool __runOriginal)
    {
        if (__runOriginal)
            StrRunLifecycle.Complete(__instance, __0);
    }
}

// This overload runs after the previous save finishes and before ToSave captures
// the extension data. Resaving an already serialized run must never advance it.
[HarmonyPatch(typeof(RunSaveManager), nameof(RunSaveManager.SaveRun), typeof(AbstractRoom))]
internal static class StrRunSavingPatch
{
    private static void Prefix(out Action? __state) => __state = MossRoomRunState.OnRunSaving();

    private static void Postfix(ref Task __result, Action? __state, bool __runOriginal)
    {
        if (__state == null)
            return;
        if (!__runOriginal)
            __state();
        else
            __result = RollBackOnFailure(__result, __state);
    }

    private static async Task RollBackOnFailure(Task write, Action undo)
    {
        try { await write; }
        catch
        {
            undo();
            throw;
        }
    }
}
