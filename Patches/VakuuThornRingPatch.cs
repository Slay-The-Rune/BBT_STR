using BBT_STR.Relics;
using HarmonyLib;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Events;

namespace BBT_STR.Patches;

[HarmonyPatch(typeof(Vakuu), "Pool2", MethodType.Getter)]
internal static class VakuuThornRingPatch
{
    private static readonly Func<AncientEventModel, RelicModel, string, EventOption> CreateRelicOption =
        AccessTools.MethodDelegate<Func<AncientEventModel, RelicModel, string, EventOption>>(
            AccessTools.Method(typeof(AncientEventModel), "RelicOption", [typeof(RelicModel), typeof(string)]));

    private static void Postfix(Vakuu __instance, List<EventOption> __result) =>
        __result.Add(CreateRelicOption(__instance, ModelDb.Relic<ThornRing>().ToMutable(), "INITIAL"));
}
