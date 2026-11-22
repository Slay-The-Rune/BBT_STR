using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.RelicPools;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Relics;

[RegisterRelic(typeof(EventRelicPool))]
public sealed class BlackShard : ModRelicTemplate
{
    internal const decimal DamageBonus = 0.5m;
    private const string IconTexture = "res://BBT_STR/images/relics/black_shard.png";

    private bool _flashedThisCombat;

    public override RelicRarity Rarity => RelicRarity.Ancient;
    public override bool IsAllowedInShops => false;

    public override RelicAssetProfile AssetProfile =>
        new(IconPath: IconTexture, IconOutlinePath: IconTexture, BigIconPath: IconTexture);

    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Bonus", DamageBonus * 100m)];

    public override decimal ModifyDamageMultiplicative(
        Creature? target, decimal amount, ValueProp props, Creature? dealer, CardModel? cardSource, CardPlay? cardPlay) =>
        DealsBonus(dealer, target) ? 1m + DamageBonus : 1m;

    public override Task AfterDamageGiven(
        PlayerChoiceContext choiceContext, Creature? dealer, DamageResult result,
        ValueProp props, Creature target, CardModel? cardSource)
    {
        if (_flashedThisCombat || !DealsBonus(dealer, target))
            return Task.CompletedTask;

        _flashedThisCombat = true;
        Flash();
        return Task.CompletedTask;
    }

    public override Task AfterCombatEnd(CombatRoom room)
    {
        _flashedThisCombat = false;
        return Task.CompletedTask;
    }

    private bool DealsBonus(Creature? dealer, Creature? target)
    {
        if (!IsOwnerDamage(dealer) || target?.CombatState?.Encounter is not { } encounter)
            return false;

        return encounter.RoomType is RoomType.Elite or RoomType.Boss;
    }

    private bool IsOwnerDamage(Creature? dealer)
    {
        if (dealer == null)
            return false;
        if (dealer == Owner.Creature)
            return true;

        var osty = Owner.Osty;
        return osty != null && dealer == osty;
    }
}
