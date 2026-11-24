using BBT_STR.Enchantments;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Models.RelicPools;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Relics;

[RegisterRelic(typeof(EventRelicPool))]
public sealed class GoldenScarf : ModRelicTemplate
{
    internal const int CardCount = 5;
    private const string IconTexture = "res://BBT_STR/images/relics/golden_scarf.png";

    public override RelicRarity Rarity => RelicRarity.Ancient;
    public override bool IsAllowedInShops => false;

    public override RelicAssetProfile AssetProfile =>
        new(IconPath: IconTexture, IconOutlinePath: IconTexture, BigIconPath: IconTexture);

    public override async Task AfterObtained()
    {
        var prompt = new LocString("relics", Id.Entry + ".selectionPrompt");
        var prefs = new CardSelectorPrefs(prompt, CardCount);
        var deck = Owner.Deck.Cards.ToList();
        var selected = (await CardSelectCmd.FromDeckGeneric(Owner, prefs, GoldenScarfWeave.CanRewrite))
            .OrderBy(card => deck.IndexOf(card))
            .ToList();
        if (selected.Count == 0)
            return;

        var rng = Owner.PlayerRng.Transformations;
        foreach (var card in selected)
        {
            var payload = GoldenScarfMath.BuildPayload(card, rng);
            Rewrite(card, payload);
            var combatCards = card.Owner.PlayerCombatState?.AllCards;
            if (combatCards == null)
                continue;

            foreach (var clone in combatCards.Where(clone => clone.DeckVersion == card).ToList())
                Rewrite(clone, payload);
        }

        Flash();
        CardCmd.Preview(selected, 1.2f, CardPreviewStyle.MessyLayout);
    }

    private static void Rewrite(CardModel card, string payload)
    {
        if (!GoldenScarfWeave.CanRewrite(card) || !GoldenScarfMath.TryRead(payload, out _, out _))
            return;

        var upgradeLevel = card.CurrentUpgradeLevel;
        if (upgradeLevel > 0)
            card.DowngradeInternal();

        var enchantment = (GoldenScarfWeave)ModelDb.Enchantment<GoldenScarfWeave>().ToMutable();
        enchantment.Payload = payload;
        CardCmd.Enchant(enchantment, card, 1m);
        for (var i = 0; i < upgradeLevel; i++)
        {
            card.UpgradeInternal();
            card.FinalizeUpgradeInternal();
        }
    }
}
