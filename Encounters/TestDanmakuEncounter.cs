using System.Collections.Generic;
using BBT_STR.Monsters;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Acts;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Rooms;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Encounters;

/// <summary>
/// 寮瑰箷璇曠偣璋冭瘯閬亣锛氫粎鍙€氳繃鎺у埗鍙?<c>fight TEST_DANMAKU_ENCOUNTER</c> 杩涘叆锛屼笉杩涜蛋寤婃睜銆?/// </summary>
[RegisterGlobalEncounter]
public sealed class TestDanmakuEncounter : ModEncounterTemplate
{
    public override RoomType RoomType => RoomType.Monster;

    public override bool IsMock => true;

    public override bool IsValidForAct(ActModel act) => false;

    public override IEnumerable<MonsterModel> AllPossibleMonsters =>
        [ModelDb.Monster<TestDanmakuEnemy>()];

    protected override IReadOnlyList<(MonsterModel, string?)> GenerateMonsters() =>
        [(ModelDb.Monster<TestDanmakuEnemy>().ToMutable(), null)];
}
