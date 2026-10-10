using System;
using System.Threading.Tasks;
using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;

namespace BBT_STR.Patches;

/// <summary>
/// 多名弹幕怪同场时并行执行敌人回合 TakeTurn，使多份弹幕同框同时进行。
/// </summary>
[HarmonyPatch(typeof(CombatManager), "ExecuteEnemyTurn")]
internal static class DanmakuParallelEnemyTurnPatch
{
    [HarmonyPrefix]
    private static bool Prefix(CombatManager __instance, object[] __args, ref Task __result)
    {
        if (!DanmakuParallelEnemyTurn.ShouldParallelize(__instance.DebugOnlyGetState()))
            return true;

        object? turnState = null;
        Func<Task>? actionDuringEnemyTurn = null;
        foreach (var arg in __args)
        {
            if (arg is Func<Task> action)
                actionDuringEnemyTurn = action;
            else if (arg != null && arg.GetType().Name == "CombatTurnState")
                turnState = arg;
        }

        __result = DanmakuParallelEnemyTurn.ExecuteAsync(__instance, turnState, actionDuringEnemyTurn);
        return false;
    }
}
