using System;
using System.Threading;
using System.Threading.Tasks;
using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;

namespace BBT_STR.Patches;

/// <summary>
/// 弹幕战在清框后校验敌人回合，支持多名弹幕怪同框行动。
/// </summary>
[HarmonyPatch(typeof(CombatManager), "ExecuteEnemyTurn")]
internal static class DanmakuParallelEnemyTurnPatch
{
    [HarmonyPrefix]
    private static bool Prefix(CombatManager __instance, object[] __args, ref Task __result)
    {
        if (!DanmakuCombatGate.IsDanmakuCombat(__instance.DebugOnlyGetState()))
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

/// <summary>
/// 黏液弹可以先把招式交回去，框留到弹自己消失。
/// 切回玩家回合、发下一手牌之前，先等这场框、弹和灵魂离场。
/// </summary>
[HarmonyPatch(typeof(CombatManager), "EndEnemyTurn")]
internal static class DanmakuArenaClearsBeforePlayerTurnPatch
{
    private static int _reentry;

    [HarmonyPrefix]
    private static bool Prefix(CombatManager __instance, object[] __args, ref Task __result)
    {
        if (Volatile.Read(ref _reentry) > 0
            || (DanmakuPhase.IsSettled && !DanmakuBulletNetworkState.HasPending(__instance.DebugOnlyGetState())))
            return true;

        __result = RunAsync(__instance, __args);
        return false;
    }

    private static async Task RunAsync(CombatManager instance, object[] args)
    {
        if (!await DanmakuPhase.WaitUntilClearAsync(instance.DebugOnlyGetState()))
            return;

        Interlocked.Increment(ref _reentry);
        try
        {
            var method = AccessTools.DeclaredMethod(typeof(CombatManager), "EndEnemyTurn");
            if (method == null)
                return;

            if (method.Invoke(instance, args) is Task task)
                await task;
        }
        finally
        {
            Interlocked.Decrement(ref _reentry);
        }
    }
}
