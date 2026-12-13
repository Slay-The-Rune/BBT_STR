using System.Threading.Tasks;
using BBT_STR.Act4;
using BBT_STR.Events;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Models.Events;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Patches;

/// <summary>
/// 保留开场对白。黄魂和紫魂演出结束时也会提交换幕投票。
/// </summary>
[HarmonyPatch(typeof(TheArchitect), "WinRun")]
internal static class ArchitectEndingCgPatch
{
    [HarmonyPrefix]
    private static bool Prefix(TheArchitect __instance, ref Task __result)
    {
        if (__instance.Owner?.RunState is not RunState state || !ArchitectAct.CanEnter(state)
            || state.CurrentActIndex != ArchitectAct.Index - 1 || state.CurrentRoom?.IsVictoryRoom != true)
            return true;

        if (ArchitectYellowCg.ShouldPlay(__instance))
        {
            __result = ArchitectYellowCg.PlayEndingAsync(__instance);
            return false;
        }

        if (ArchitectPurpleCg.ShouldPlay(__instance))
            __result = ArchitectPurpleCg.PlayEndingAsync(__instance);
        else
        {
            __result = Task.CompletedTask;
            if (LocalContext.IsMe(__instance.Owner))
            {
                if (state.Players.Count > 1)
                    NCombatRoom.Instance?.SetWaitingForOtherPlayersOverlayVisible(true);
                RunManager.Instance.ActChangeSynchronizer.SetLocalPlayerReady();
            }
        }
        return false;
    }
}
