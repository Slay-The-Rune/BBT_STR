using System.Reflection.Emit;
using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Save;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Patches;

/// <summary>
/// 弹幕战死亡决策期间拦截原版 Game Over 与跑局结束，待决策后再结算。
/// </summary>
[HarmonyPatch(typeof(NRun), nameof(NRun.ShowGameOverScreen))]
internal static class DanmakuDeathSuppressVanillaGameOverPatch
{
    [HarmonyPrefix]
    private static bool Prefix() => !DanmakuDeathSource.ShouldSuppressVanillaGameOver();
}

[HarmonyPatch(typeof(RunManager), nameof(RunManager.OnEnded))]
internal static class DanmakuDeathDeferRunEndPatch
{
    [HarmonyPrefix]
    private static bool Prefix(bool isVictory, ref PostRunProgressUpdateResult __result)
    {
        if (!DanmakuDeathSource.ShouldSuppressVanillaGameOver() || isVictory)
            return true;

        // No run has ended. A non-null run snapshot would notify post-run observers
        // even though the original method and the game-over screen were skipped.
        __result = default;
        return false;
    }
}

[HarmonyPatch(typeof(RunManager), nameof(RunManager.CleanUp))]
internal static class DanmakuDeathCleanUpPatch
{
    internal static bool SupportsConnectedRetry { get; private set; }
    private static INetGameService? _retainedService;

    // Scope the exception to the single synchronous CleanUp call. A real quit,
    // disconnect or error during the asynchronous reload still closes the lobby.
    internal static void CleanUpForRetry(RunManager manager)
    {
        if (!SupportsConnectedRetry)
            throw new InvalidOperationException("Unsupported multiplayer cleanup");
        _retainedService = manager.NetService;
        try { manager.CleanUp(graceful: true); }
        finally { _retainedService = null; }
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var disconnect = AccessTools.Method(typeof(INetGameService), nameof(INetGameService.Disconnect),
            [typeof(NetError), typeof(bool)]);
        var calls = code.Where(i => i.Calls(disconnect)).ToList();
        SupportsConnectedRetry = calls.Count == 1;
        if (SupportsConnectedRetry)
        {
            calls[0].opcode = OpCodes.Call;
            calls[0].operand = AccessTools.Method(typeof(DanmakuDeathCleanUpPatch), nameof(DisconnectUnlessRetained));
        }
        return code;
    }

    private static void DisconnectUnlessRetained(INetGameService service, NetError reason, bool now)
    {
        if (!ReferenceEquals(service, _retainedService))
            service.Disconnect(reason, now);
    }

    [HarmonyPrefix]
    private static void Prefix()
    {
        DanmakuDeathHandler.CancelPendingDecision();
        StrRunLifecycle.Detach();
        DanmakuDeathGraceController.ClearState();
    }
}
