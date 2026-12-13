using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Rooms;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;
using BBT_STR.Monsters;

namespace BBT_STR.Act4;

[RegisterGlobalEncounter]
public sealed class ArchitectElite : ModEncounterTemplate
{
    public override RoomType RoomType => RoomType.Elite;
    public override bool IsValidForAct(ActModel act) => ArchitectAct.IsFinale(act);
    public override IEnumerable<MonsterModel> AllPossibleMonsters => [ModelDb.Monster<TestDanmakuEnemy>()];
    protected override IReadOnlyList<(MonsterModel, string?)> GenerateMonsters() =>
        [(ModelDb.Monster<TestDanmakuEnemy>().ToMutable(), null)];
}

[RegisterGlobalEncounter]
public sealed class ArchitectFinale : ModEncounterTemplate
{
    private const string Background = "res://scenes/backgrounds/the_architect_event_encounter/";
    private const string MapPath = "res://BBT_STR/images/ui/architect_map";
    private const string Icon = "res://BBT_STR/images/ui/architect_icon.png";
    public override RoomType RoomType => RoomType.Boss;
    public override bool IsValidForAct(ActModel act) => ArchitectAct.IsFinale(act);
    protected override bool UseActCombatBackground => false;

    public override EncounterAssetProfile AssetProfile => new(
        BackgroundScenePath: Background + "the_architect_event_encounter_background.tscn",
        BackgroundLayersDirectoryPath: Background + "layers",
        MapNodeAssetPaths: [MapPath + ".png", Icon],
        RunHistoryIconPath: Icon, RunHistoryIconOutlinePath: Icon);

    public override string BossNodePath
    {
        get
        {
            // The vanilla static boss node expects a paired outline texture.
            if (!PreloadManager.Cache.ContainsKey(MapPath + "_outline.png"))
                PreloadManager.Cache.SetAsset(MapPath + "_outline.png",
                    PreloadManager.Cache.GetTexture2D(MapPath + ".png"));
            return MapPath;
        }
    }
    public override IEnumerable<MonsterModel> AllPossibleMonsters =>
        [ModelDb.Monster<PlagueArchitect>(), ModelDb.Monster<AncientVision>()];

    protected override IReadOnlyList<(MonsterModel, string?)> GenerateMonsters() =>
        [(ModelDb.Monster<PlagueArchitect>().ToMutable(), null)];
}
