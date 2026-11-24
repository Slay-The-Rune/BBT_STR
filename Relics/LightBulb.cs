using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.RelicPools;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Relics;

[RegisterRelic(typeof(EventRelicPool))]
public sealed class LightBulb : ModRelicTemplate
{
    private const string IconTexture = "res://BBT_STR/images/relics/light_bulb.png";

    public override RelicRarity Rarity => RelicRarity.Ancient;
    public override bool IsAllowedInShops => false;

    public override RelicAssetProfile AssetProfile =>
        new(IconPath: IconTexture, IconOutlinePath: IconTexture, BigIconPath: IconTexture);

    protected override IEnumerable<DynamicVar> CanonicalVars => [new PowerVar<ArtifactPower>(1m)];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips => [HoverTipFactory.FromPower<ArtifactPower>()];

    public override async Task BeforeCombatStart()
    {
        Flash();
        await PowerCmd.Apply<ArtifactPower>(
            new ThrowingPlayerChoiceContext(), Owner.Creature, DynamicVars["ArtifactPower"].BaseValue, Owner.Creature, null);
    }
}
