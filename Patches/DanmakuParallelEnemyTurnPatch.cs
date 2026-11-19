using System.Reflection;
using System.Threading.Tasks;
using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;

namespace BBT_STR.Patches;

/// <summary>
/// 多名弹幕怪同场时并行执行敌人回合 TakeTurn，使多份弹幕同框同时进行。
/// </summary>
[HarmonyPatch]
internal static class DanmakuParallelEnemyTurnPatch
{
    private static bool Prepare() => Sts2PrivateApi.ExecuteEnemyTurn != null;

    private static MethodBase? TargetMethod() => Sts2PrivateApi.ExecuteEnemyTurn;

    [HarmonyPrefix]
    private static bool Prefix(CombatManager __instance, object[] __args, ref Task __result)
    {
        if (!DanmakuParallelEnemyTurn.ShouldParallelize(__instance.DebugOnlyGetState()))
            return true;

        var (turnState, duringTurn, cancellation) = Sts2PrivateApi.ReadEnemyTurn(__instance, __args);
        __result = DanmakuParallelEnemyTurn.ExecuteAsync(__instance, turnState, duringTurn, cancellation);
        return false;
    }
}
