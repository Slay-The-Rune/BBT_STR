using BBT_STR.Shop;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;

namespace BBT_STR.Patches;

[HarmonyPatch(typeof(NMerchantInventory), nameof(NMerchantInventory.Open))]
internal static class MerchantShopPatch
{
    [HarmonyPostfix]
    private static void Open(NMerchantInventory __instance)
    {
        // Blitz and the fake merchant have different inventories and screen contexts.
        if (NMerchantRoom.Instance is not NStandardMerchantRoom room ||
            room.Inventory != __instance || __instance.Inventory is not { } inventory)
            return;

        if (__instance.GetNodeOrNull<Control>(MoonlitShop.NodeName) is { } existing)
        {
            existing.Show();
            return;
        }

        try
        {
            var shop = new MoonlitShop(__instance, inventory);
            shop.Attach();
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"Moonlit shop disabled for this visit: {ex}");
        }
    }
}
