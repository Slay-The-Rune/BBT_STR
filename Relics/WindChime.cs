using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Models.RelicPools;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Relics;

[RegisterRelic(typeof(EventRelicPool))]
public sealed class WindChime : ModRelicTemplate
{
    private const string IconTexture = "res://BBT_STR/images/relics/wind_chime.png";
    private const int DowngradeCount = 3;

    public override RelicRarity Rarity => RelicRarity.Ancient;
    public override bool IsAllowedInShops => false;
    protected override bool IncludeEnergyHoverTip => true;

    public override RelicAssetProfile AssetProfile =>
        new(IconPath: IconTexture, IconOutlinePath: IconTexture, BigIconPath: IconTexture);

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CardsVar(DowngradeCount),
        new EnergyVar(1),
    ];

    public override Task BeforeCombatStart()
    {
        var upgraded = Owner.Deck.Cards.Where(card => card.IsUpgraded).ToList();
        var rng = Owner.PlayerRng.Transformations;
        for (var i = upgraded.Count - 1; i > 0; i--)
        {
            var swap = rng.NextInt(0, i + 1);
            (upgraded[i], upgraded[swap]) = (upgraded[swap], upgraded[i]);
        }

        var chosen = upgraded.Take(DowngradeCount).ToList();
        if (chosen.Count == 0)
            return Task.CompletedTask;

        var combatCards = Owner.PlayerCombatState?.AllCards.ToList();
        foreach (var card in chosen)
        {
            CardCmd.Downgrade(card);
            if (combatCards == null)
                continue;

            foreach (var clone in combatCards)
            {
                if (clone.DeckVersion == card && clone.IsUpgraded)
                    CardCmd.Downgrade(clone);
            }
        }

        CardCmd.Preview(chosen, 1.2f, CardPreviewStyle.MessyLayout);
        return Task.CompletedTask;
    }

    public override async Task AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (!participants.Contains(Owner.Creature))
            return;

        Flash();
        await PlayerCmd.GainEnergy(DynamicVars.Energy.BaseValue, Owner);
    }
}
