using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using BBT_STR.Combat;
using BBT_STR.Compatibility;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;

namespace BBT_STR.Patches;

/// <summary>
/// 弹幕战在清框后校验敌人回合，支持多名弹幕怪同框行动。
/// </summary>
[HarmonyPatch]
internal static class DanmakuParallelEnemyTurnPatch
{
    private static bool Prepare() => EnemyTurnApi.Current != null;
    private static MethodBase TargetMethod() => EnemyTurnApi.Current!.Execute;

    [HarmonyPrefix]
    private static bool Prefix(CombatManager __instance, object[] __args, ref Task __result)
    {
        if (!DanmakuCombatGate.IsDanmakuCombat(__instance.DebugOnlyGetState()))
            return true;

        var api = EnemyTurnApi.Current!;
        __result = DanmakuParallelEnemyTurn.ExecuteAsync(__instance, api.GetTurnState(__args), api.GetAction(__args));
        return false;
    }
}

/// <summary>
/// 黏液弹可以先把招式交回去，框留到弹自己消失。
/// 切回玩家回合、发下一手牌之前，先等这场框、弹和灵魂离场。
/// </summary>
[HarmonyPatch]
internal static class DanmakuArenaClearsBeforePlayerTurnPatch
{
    private static int _reentry;
    private static bool Prepare() => EnemyTurnApi.Current != null;
    private static MethodBase TargetMethod() => EnemyTurnApi.Current!.End;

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
        var combat = instance.DebugOnlyGetState();
        if (!await DanmakuPhase.WaitUntilClearAsync(combat) || !DanmakuPhase.IsCurrentCombat(combat))
            return;

        Task task;
        Interlocked.Increment(ref _reentry);
        try
        {
            task = (Task)EnemyTurnApi.Current!.End.Invoke(instance, args)!;
        }
        finally
        {
            Interlocked.Decrement(ref _reentry);
        }
        await task;
    }
}
