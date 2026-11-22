using BBT_STR.Patches;
using BBT_STR.Powers;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.RelicPools;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Relics;

[RegisterRelic(typeof(EventRelicPool))]
public sealed class ThornRing : ModRelicTemplate
{
    private const string IconTexture = "res://BBT_STR/images/relics/thorn_ring.png";
    private const int MaxHpLoss = 2;

    public override RelicRarity Rarity => RelicRarity.Ancient;
    public override bool IsAllowedInShops => false;
    public override RelicAssetProfile AssetProfile =>
        new(IconPath: IconTexture, IconOutlinePath: IconTexture, BigIconPath: IconTexture);
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("MaxHpLoss", MaxHpLoss)];
    protected override IEnumerable<IHoverTip> AdditionalHoverTips => [HoverTipFactory.FromPower<FreezePower>()];

    public override async Task BeforeSideTurnStart(
        PlayerChoiceContext choiceContext, CombatSide side, IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side != CombatSide.Player || !Owner.Creature.IsAlive || !participants.Contains(Owner.Creature))
            return;

        Flash();
        await CreatureCmd.LoseMaxHp(choiceContext, Owner.Creature, MaxHpLoss, null);
    }

    public override async Task AfterDamageGiven(
        PlayerChoiceContext choiceContext, Creature? dealer, DamageResult result,
        ValueProp props, Creature target, CardModel? cardSource)
    {
        if (dealer != Owner.Creature || result.UnblockedDamage <= 0
            || !(props.IsPoweredAttack() || props.HasFlag(OrbDamagePatch.OrbDamage))
            || !FreezePower.CanFreeze(target))
            return;

        await PowerCmd.Apply<FreezePower>(
            choiceContext, target, result.UnblockedDamage, dealer, cardSource, silent: true);
    }
}
