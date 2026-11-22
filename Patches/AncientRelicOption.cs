using HarmonyLib;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Patches;

internal static class AncientRelicOption
{
    private static readonly Func<AncientEventModel, RelicModel, string, EventOption> Create =
        AccessTools.MethodDelegate<Func<AncientEventModel, RelicModel, string, EventOption>>(
            AccessTools.Method(typeof(AncientEventModel), "RelicOption", [typeof(RelicModel), typeof(string)]));

    internal static EventOption For<T>(AncientEventModel ancient) where T : RelicModel =>
        Create(ancient, ModelDb.Relic<T>().ToMutable(), "INITIAL");
}
