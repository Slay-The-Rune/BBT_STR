using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Relics;

public sealed class ConcaveLens : StrRelic
{
    internal const decimal Percent = 0.35m;
    private const string IconTexture = "res://BBT_STR/images/relics/convex_lens.png";

    public override RelicRarity Rarity => RelicRarity.Shop;

    protected override string Art => IconTexture;

    protected override IEnumerable<DynamicVar> CanonicalVars => [new DynamicVar("Percent", Percent * 100m)];
}
