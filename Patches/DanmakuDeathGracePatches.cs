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

        // 新版 OnEnded 返回进度结算结果。此时只是暂缓死亡，不写入跑局进度。
        __result = PostRunProgressUpdateResult.Unsuccessful(RunManager.Instance.ToSave(null));
        return false;
    }
}

[HarmonyPatch(typeof(NGame), nameof(NGame.ReturnToMainMenu))]
internal static class DanmakuDeathReturnToMainMenuPatch
{
    [HarmonyPrefix]
    private static void Prefix() => DanmakuDeathGraceController.PrepareForMainMenuReturn();
}

[HarmonyPatch(typeof(RunManager), nameof(RunManager.CleanUp))]
internal static class DanmakuDeathCleanUpPatch
{
    [HarmonyPrefix]
    private static void Prefix()
    {
        DanmakuDeathHandler.CancelPendingDecision();
        DanmakuMultiplayerNetRegistration.ClearHandlerBindings();
        DanmakuDeathGraceController.ClearState();
    }
}
