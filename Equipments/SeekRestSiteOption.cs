using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Equipments;

/// <summary>火堆「探寻」：获得本局种子绑定的第二件六魂装备，本局仅一次。</summary>
public sealed class SeekRestSiteOption : ModRestSiteOptionTemplate
{
    private readonly string _iconPath;

    public override string OptionId => "SEEK";

    public override LocString CustomTitle => new("events", "BBT_STR_REST_SEEK.title");

    public override LocString Description => new("events", "BBT_STR_REST_SEEK.description");

    public override string? CustomIconPath => _iconPath;

    public override RestSiteOptionAssetProfile AssetProfile => new(_iconPath);

    public SeekRestSiteOption(Player owner)
        : base(owner)
    {
        _iconPath = SoulEquipmentKinds.ImagePath(SoulEquipmentKind.Blue);
        if (owner.RunState is RunState state
            && SoulEquipmentRunState.TryGetRestKind(state, out var kind))
            _iconPath = SoulEquipmentKinds.ImagePath(kind);
    }

    public override async Task<bool> OnSelect()
    {
        if (Owner.RunState is not RunState state)
            return false;

        if (!SoulEquipmentRunState.TryGetRestKind(state, out var kind))
            return false;

        SoulEquipmentRunState.MarkSeekUsed(state);
        await RelicCmd.Obtain(SoulEquipmentRunState.MutableRelic(kind), Owner);
        return true;
    }
}
