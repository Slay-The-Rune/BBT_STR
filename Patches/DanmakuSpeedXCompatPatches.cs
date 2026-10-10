using System.Reflection;
using System.Threading;
using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;

namespace BBT_STR.Patches;

/// <summary>
/// SpeedX 的 Wait / Timer 前缀会缩短等待。弹幕阶段再除回去，出牌加速不受影响。
/// 与 SpeedX 谁先跑都可以：一边乘倍率、一边除倍率。
/// </summary>
[HarmonyPatch(typeof(Cmd), nameof(Cmd.Wait), typeof(float), typeof(CancellationToken), typeof(bool))]
[HarmonyAfter(DanmakuTimingLock.SpeedXHarmonyId)]
internal static class DanmakuCmdWaitSpeedXCompatPatch
{
    [HarmonyPrefix]
    [HarmonyPriority(Priority.Last)]
    private static void Prefix(ref float seconds) =>
        seconds = DanmakuTimingLock.RestoreExternalWait(seconds);
}

[HarmonyPatch]
[HarmonyAfter(DanmakuTimingLock.SpeedXHarmonyId)]
internal static class DanmakuGodotTimerSpeedXCompatPatch
{
    private static MethodBase TargetMethod() =>
        AccessTools.Method(typeof(CombatState), "GodotTimerTask", [typeof(double)])!;

    [HarmonyPrefix]
    [HarmonyPriority(Priority.Last)]
    private static void Prefix(ref double timeSec) =>
        timeSec = DanmakuTimingLock.RestoreExternalWait(timeSec);
}
