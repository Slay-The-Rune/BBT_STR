using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models.RelicPools;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Relics;

[RegisterRelic(typeof(SharedRelicPool))]
public sealed class ConcaveLens : ModRelicTemplate
{
    internal const decimal Percent = 0.35m;
    private const string IconTexture = "res://BBT_STR/images/relics/convex_lens.png";

    public override RelicRarity Rarity => RelicRarity.Shop;

    public override RelicAssetProfile AssetProfile =>
        new(IconPath: IconTexture, IconOutlinePath: IconTexture, BigIconPath: IconTexture);

    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Percent", Percent * 100m)];
}
