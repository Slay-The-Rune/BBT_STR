using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models.RelicPools;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Relics;

[RegisterRelic(typeof(EventRelicPool))]
public sealed class PendantBox : ModRelicTemplate
{
    internal const decimal FlatSeconds = 0.3m;
    private const string IconTexture = "res://BBT_STR/images/relics/pendant_box.png";

    public override RelicRarity Rarity => RelicRarity.Ancient;
    public override bool IsAllowedInShops => false;

    public override RelicAssetProfile AssetProfile =>
        new(IconPath: IconTexture, IconOutlinePath: IconTexture, BigIconPath: IconTexture);
}
