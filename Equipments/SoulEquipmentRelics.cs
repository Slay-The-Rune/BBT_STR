using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models.RelicPools;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Equipments;

/// <summary>六魂色彩装备：不进遗物池，仅由本局种子序列 / 调试指令给予。</summary>
public abstract class SoulEquipmentRelic : ModRelicTemplate
{
    internal abstract SoulEquipmentKind Kind { get; }

    public override RelicRarity Rarity => RelicRarity.Event;

    public override bool IsAllowedInShops => false;

    public override string? CustomIconPath => SoulEquipmentKinds.ImagePath(Kind);

    public override string? CustomIconOutlinePath => CustomIconPath;

    public override string? CustomBigIconPath => CustomIconPath;

    public override RelicAssetProfile AssetProfile
    {
        get
        {
            var path = SoulEquipmentKinds.ImagePath(Kind);
            return new RelicAssetProfile(IconPath: path, IconOutlinePath: path, BigIconPath: path);
        }
    }

    protected override bool IsAllowedInternal(IRunState runState) => false;

    public override Task AfterObtained()
    {
        SoulEquipmentRunState.OnObtained(this);
        return Task.CompletedTask;
    }

    public override Task AfterRemoved()
    {
        SoulEquipmentRunState.OnRemoved(this);
        return base.AfterRemoved();
    }
}

[RegisterRelic(typeof(EventRelicPool))]
public sealed class BalletShoes : SoulEquipmentRelic
{
    internal override SoulEquipmentKind Kind => SoulEquipmentKind.Blue;
}

[RegisterRelic(typeof(EventRelicPool))]
public sealed class ToyKnife : SoulEquipmentRelic
{
    internal override SoulEquipmentKind Kind => SoulEquipmentKind.Cyan;
}

[RegisterRelic(typeof(EventRelicPool))]
public sealed class EmptyGun : SoulEquipmentRelic
{
    internal override SoulEquipmentKind Kind => SoulEquipmentKind.Yellow;
}

[RegisterRelic(typeof(EventRelicPool))]
public sealed class BurntPan : SoulEquipmentRelic
{
    internal override SoulEquipmentKind Kind => SoulEquipmentKind.Green;
}

[RegisterRelic(typeof(EventRelicPool))]
public sealed class ToughGloves : SoulEquipmentRelic
{
    internal override SoulEquipmentKind Kind => SoulEquipmentKind.Orange;
}

[RegisterRelic(typeof(EventRelicPool))]
public sealed class TornNotebook : SoulEquipmentRelic
{
    internal override SoulEquipmentKind Kind => SoulEquipmentKind.Purple;
}
