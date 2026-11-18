using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Equipments;

/// <summary>火堆「探寻」：获得本局种子绑定的第二件六魂装备，消耗后续火堆的探寻资格。</summary>
public sealed class SeekRestSiteOption : ModRestSiteOptionTemplate
{
    private static readonly HashSet<Player> PendingSelections = new();
    private readonly RunState? _offeredRun;
    private readonly SoulEquipmentKind _kind;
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
            && SoulEquipmentRunState.ShouldOfferRest(state)
            && SoulEquipmentRunState.TryGetRestKind(state, out _kind))
        {
            _offeredRun = state;
            _iconPath = SoulEquipmentKinds.ImagePath(_kind);
        }
    }

    public override async Task<bool> OnSelect()
    {
        // In co-op each player already has an option list for this rest site.
        // A teammate's choice may reach different peers in a different order.
        if (_offeredRun is not { } state
            || !ReferenceEquals(Owner.RunState, state)
            || SoulEquipmentRunState.PlayerHas(Owner, _kind)
            || !PendingSelections.Add(Owner))
            return false;

        try
        {
            var relic = (SoulEquipmentRelic)SoulEquipmentRunState.MutableRelic(_kind);
            try
            {
                await RelicCmd.Obtain(relic, Owner);
            }
            catch (Exception ex)
            {
                MainFile.Logger.Error($"Seek relic grant interrupted: {ex}");
                if (!WasGranted())
                    return false;

                // The vanilla command inserts the relic before running its obtain callback.
                SoulEquipmentRunState.OnObtained(relic);
            }

            if (!WasGranted())
                return false;

            SoulEquipmentRunState.MarkSeekUsed(state);
            return true;

            bool WasGranted() => Owner.Relics.Any(owned => ReferenceEquals(owned, relic));
        }
        finally
        {
            PendingSelections.Remove(Owner);
        }
    }
}
