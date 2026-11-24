using BBT_STR.Relics;
using HarmonyLib;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Models.Events;

namespace BBT_STR.Patches;

[HarmonyPatch(typeof(Tanx), "BaseOptionPool", MethodType.Getter)]
internal static class TanxBlackShardPatch
{
    private static void Postfix(Tanx __instance, ref IEnumerable<EventOption> __result)
    {
        var options = __result.ToList();
        options.Add(AncientRelicOption.For<BlackShard>(__instance));
        __result = options;
    }
}
