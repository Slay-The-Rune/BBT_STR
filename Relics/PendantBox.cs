using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Relics;

public sealed class PendantBox : StrRelic
{
    internal const decimal FlatSeconds = 0.3m;
    private const string IconTexture = "res://BBT_STR/images/relics/pendant_box.png";

    public override RelicRarity Rarity => RelicRarity.Ancient;
    public override bool IsAllowedInShops => false;

    protected override string Art => IconTexture;
}
