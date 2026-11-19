using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Equipments;

/// <summary>火堆「探寻」：获得本局种子绑定的第二件六魂装备，本局仅一次。</summary>
public sealed class SeekRestSiteOption : ModRestSiteOptionTemplate
{
    private static readonly HashSet<Player> GrantsInProgress = [];
    private readonly string _iconPath;
    private readonly SoulEquipmentKind? _offeredKind;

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
        {
            _offeredKind = kind;
            _iconPath = SoulEquipmentKinds.ImagePath(kind);
        }
    }

    public override async Task<bool> OnSelect()
    {
        if (Owner.RunState is not RunState state || _offeredKind is not { } kind
            || SoulEquipmentRunState.PlayerHas(Owner, kind) || !GrantsInProgress.Add(Owner))
            return false;

        try
        {
            await RelicCmd.Obtain(SoulEquipmentRunState.MutableRelic(kind), Owner);
        }
        catch (Exception ex)
        {
            MainFile.Logger.Error($"Failed to finish granting {kind} from Seek: {ex}");
        }
        finally
        {
            GrantsInProgress.Remove(Owner);
        }

        if (!SoulEquipmentRunState.PlayerHas(Owner, kind))
            return false;

        SoulEquipmentRunState.MarkSeekUsed(state);
        return true;
    }
}
