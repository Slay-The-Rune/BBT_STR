using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Models.Powers;

namespace BBT_STR.Patches;

/// <summary>
/// 人工制品会挡掉下一次减益。把魂缚锁链标成增益后，灯泡开场给的人工制品不再吃掉女王的第一层锁链。效果本身不变。
/// </summary>
[HarmonyPatch(typeof(ChainsOfBindingPower), nameof(ChainsOfBindingPower.Type), MethodType.Getter)]
internal static class QueenChainsOfBindingPatch
{
    private static void Postfix(ref PowerType __result) => __result = PowerType.Buff;
}
