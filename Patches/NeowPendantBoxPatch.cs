using BBT_STR.Relics;
using HarmonyLib;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Models.Events;

namespace BBT_STR.Patches;

[HarmonyPatch(typeof(Neow), "PositiveOptions", MethodType.Getter)]
internal static class NeowPendantBoxPatch
{
    private static void Postfix(Neow __instance, ref IEnumerable<EventOption> __result)
    {
        var options = __result.ToList();
        options.Add(AncientRelicOption.For<PendantBox>(__instance));
        __result = options;
    }
}
