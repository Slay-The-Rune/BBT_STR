using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Save;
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
    [HarmonyPrefix]
    private static void Prefix()
    {
        DanmakuDeathHandler.CancelPendingDecision();
        StrRunLifecycle.Detach();
        DanmakuDeathGraceController.ClearState();
    }
}
