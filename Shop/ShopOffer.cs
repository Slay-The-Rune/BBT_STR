using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Potions;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;

namespace BBT_STR.Shop;

// A snapshot for drawing. The entry itself remains the authority for price and availability.
internal sealed record ShopOffer(MerchantEntry Entry, string Title, string Subtitle, string Description,
    Texture2D? Icon, int Price, bool OnSale = false)
{
    public bool CanInspect => Entry is MerchantCardEntry or MerchantRelicEntry;

    public static ShopOffer Read(MerchantEntry entry)
    {
        if (!entry.IsStocked)
            return new(entry, MoonlitShop.Text("sold"), "", "", null, 0);

        return entry switch
        {
            MerchantCardEntry { CreationResult.Card: var card } c =>
                new(entry, card.Title, CardStats(card), card.GetDescriptionForPile(PileType.None),
                    card.Portrait, c.Cost, c.IsOnSale),
            MerchantRelicEntry { Model: { } relic } =>
                new(entry, relic.Title.GetFormattedText(),
                    new LocString("gameplay_ui", "RELIC_RARITY." + relic.Rarity.ToString().ToUpperInvariant()).GetFormattedText(),
                    relic.DynamicDescription.GetFormattedText(), relic.Icon, entry.Cost),
            MerchantPotionEntry { Model: { } potion } =>
                new(entry, potion.Title.GetFormattedText(), potion.Rarity.ToLocString().GetFormattedText(),
                    potion.DynamicDescription.GetFormattedText(), potion.Image, entry.Cost),
            MerchantCardRemovalEntry => Removal(entry),
            _ => throw new InvalidOperationException($"Unknown shop entry {entry.GetType()}")
        };
    }

    private static ShopOffer Removal(MerchantEntry entry)
    {
        var description = new LocString("merchant_room", "MERCHANT.cardRemovalService.description");
        description.Add("Amount", MerchantCardRemovalEntry.PriceIncrease);
        return new(entry, new LocString("merchant_room", "MERCHANT.cardRemovalService.title").GetFormattedText(),
            MoonlitShop.Text("remove"), description.GetFormattedText(), null, entry.Cost);
    }

    private static string CardStats(CardModel card)
    {
        var stats = new List<string> { card.Rarity.ToLocString().GetFormattedText(), card.Type.ToLocString().GetFormattedText() };
        var energy = card.EnergyCost;
        var cost = energy.GetWithModifiers(CostModifiers.All);
        if (energy.CostsX || cost >= 0)
            stats.Add($"{MoonlitShop.Text("energy")} {(energy.CostsX ? "X" : cost.ToString())}");
        if (card.HasStarCostX || card.CurrentStarCost >= 0)
            stats.Add($"{MoonlitShop.Text("stars")} {(card.HasStarCostX ? "X" : card.GetStarCostWithModifiers().ToString())}");
        return string.Join("  /  ", stats);
    }

    public void Inspect()
    {
        switch (Entry)
        {
            case MerchantCardEntry { CreationResult.Card: var card }:
                NGame.Instance?.GetInspectCardScreen().Open([card], 0);
                break;
            case MerchantRelicEntry { Model: { } relic }:
                NGame.Instance?.GetInspectRelicScreen().Open([relic], relic);
                break;
        }
    }
}
