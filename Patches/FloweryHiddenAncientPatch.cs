using BBT_STR.Events;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Unlocks;

namespace BBT_STR.Patches;

/// <summary>
/// 生成房间期间把 Flowery 从共享先古名单里滤掉，避免它占掉一个共享先古名额。图鉴读取发生在这次调用之外，仍能按 Flowery 归类。
/// </summary>
[HarmonyPatch(typeof(RunManager), nameof(RunManager.GenerateRooms))]
internal static class FloweryRoomGenerationGate
{
    [ThreadStatic]
    private static int _depth;

    internal static bool IsActive => _depth > 0;

    private static void Prefix() => _depth++;

    private static void Finalizer() => _depth = Math.Max(0, _depth - 1);
}

[HarmonyPatch(typeof(UnlockState), nameof(UnlockState.SharedAncients), MethodType.Getter)]
internal static class FlowerySharedAncientsPatch
{
    private static void Postfix(ref IEnumerable<AncientEventModel> __result)
    {
        if (!FloweryRoomGenerationGate.IsActive)
            return;

        __result = __result.Where(ancient => ancient is not Flowery);
    }
}
