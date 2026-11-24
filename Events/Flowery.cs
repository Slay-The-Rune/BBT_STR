using BBT_STR.Relics;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;
using STS2RitsuLib.Scaffolding.Visuals.Definition;

namespace BBT_STR.Events;

/// <summary>
/// 占位先古。图鉴按它给四件遗物归类；房间生成时从共享先古名单里拿掉，正常路线遇不到。
/// </summary>
[RegisterSharedAncient]
public sealed class Flowery : ModAncientEventTemplate
{
    private const string PlaceholderIcon = "res://BBT_STR/images/relics/golden_scarf.png";

    private static readonly AncientEventStageProceduralVisualSet Stage =
        AncientEventStageProceduralVisualSetBuilder.Create()
            .Background(static cues => { cues.Single("idle", PlaceholderIcon); }, "idle")
            .Build();

    public override bool IsAllowed(IRunState runState) => false;

    public override bool IsValidForAct(ActModel act) => false;

    public override EventAssetProfile AssetProfile => new(InitialPortraitPath: PlaceholderIcon);

    public override AncientEventPresentationAssetProfile AncientPresentationAssetProfile =>
        new(PlaceholderIcon, PlaceholderIcon, PlaceholderIcon, PlaceholderIcon, Stage);

    public override IEnumerable<EventOption> AllPossibleOptions => RelicOptions();

    protected override IReadOnlyList<EventOption> GenerateInitialOptions() => AllowedOptions(RelicOptions());

    private IEnumerable<EventOption> RelicOptions() =>
    [
        CreateModRelicOption<ScarletRibbon>(),
        CreateModRelicOption<WindChime>(),
        CreateModRelicOption<LightBulb>(),
        CreateModRelicOption<GoldenScarf>(),
    ];
}
