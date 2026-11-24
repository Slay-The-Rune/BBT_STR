using BBT_STR.Events;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Events;

namespace BBT_STR.Patches;

[HarmonyPatch(typeof(NAncientDialogueLine), nameof(NAncientDialogueLine.PlaySfx))]
internal static class FloweryGreetingPatch
{
    private static bool Prefix(AncientEventModel ____ancient)
    {
        if (____ancient is not Flowery flowery)
            return true;

        flowery.PlayGreeting();
        return false;
    }
}
