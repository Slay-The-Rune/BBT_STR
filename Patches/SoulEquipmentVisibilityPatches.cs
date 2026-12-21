using System.Reflection;
using BBT_STR.Equipments;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;
using MegaCrit.Sts2.Core.Nodes.Relics;

namespace BBT_STR.Patches;

// Equipment is still owned and serialized like a relic. Only the separate
// six-SOUL bar should display it, never the regular inventory or co-op popup.
[HarmonyPatch(typeof(NRelicInventory), "Add")]
internal static class StrInventoryAdd
{
    private static bool Prefix(RelicModel __0, ref int __2)
    {
        if (__0 is SoulEquipmentRelic)
            return false;
        // The game's insertion index is based on the full inventory.
        if (__2 > 0)
            __2 -= __0.Owner.Relics.Take(__2).Count(relic => relic is SoulEquipmentRelic);
        return true;
    }
}

[HarmonyPatch]
internal static class StrInventoryVisibility
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(NRelicInventory), "Remove");
        yield return AccessTools.Method(typeof(NRelicInventory), nameof(NRelicInventory.AnimateRelic));
        yield return AccessTools.Method(typeof(NMultiplayerPlayerState), "OnRelicObtained");
        yield return AccessTools.Method(typeof(NMultiplayerPlayerState), "OnRelicRemoved");
    }

    private static bool Prefix(RelicModel __0) => __0 is not SoulEquipmentRelic;
}

[HarmonyPatch(typeof(NMultiplayerPlayerExpandedState), nameof(NMultiplayerPlayerExpandedState._Ready))]
internal static class StrExpandedInventory
{
    private static void Postfix(NMultiplayerPlayerExpandedState __instance)
    {
        if (__instance.GetNodeOrNull<Godot.Control>("%RelicContainer") is not { } container)
            return;
        var changed = false;
        foreach (var holder in container.GetChildren().OfType<NRelicBasicHolder>())
        {
            if (holder.Relic?.Model is not SoulEquipmentRelic)
                continue;
            container.RemoveChild(holder);
            holder.QueueFree();
            changed = true;
        }
        if (changed)
            AccessTools.Method(typeof(NMultiplayerPlayerExpandedState), "UpdateNavigation")?.Invoke(__instance, null);
    }
}
