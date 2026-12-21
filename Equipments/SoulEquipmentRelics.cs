using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Runs;
using BBT_STR.Relics;

namespace BBT_STR.Equipments;

/// <summary>六魂色彩装备：不进遗物池，仅由本局种子序列 / 调试指令给予。</summary>
public abstract class SoulEquipmentRelic : StrRelic
{
    internal abstract SoulEquipmentKind Kind { get; }

    public override RelicRarity Rarity => RelicRarity.Event;

    public override bool IsAllowedInShops => false;

    protected override string Art => SoulEquipmentKinds.ImagePath(Kind);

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

public sealed class BalletShoes : SoulEquipmentRelic
{
    internal override SoulEquipmentKind Kind => SoulEquipmentKind.Blue;
}

public sealed class ToyKnife : SoulEquipmentRelic
{
    internal override SoulEquipmentKind Kind => SoulEquipmentKind.Cyan;
}

public sealed class EmptyGun : SoulEquipmentRelic
{
    internal override SoulEquipmentKind Kind => SoulEquipmentKind.Yellow;
}

public sealed class BurntPan : SoulEquipmentRelic
{
    internal override SoulEquipmentKind Kind => SoulEquipmentKind.Green;
}

public sealed class ToughGloves : SoulEquipmentRelic
{
    internal override SoulEquipmentKind Kind => SoulEquipmentKind.Orange;
}

public sealed class TornNotebook : SoulEquipmentRelic
{
    internal override SoulEquipmentKind Kind => SoulEquipmentKind.Purple;
}
