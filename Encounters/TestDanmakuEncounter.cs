using System.Collections.Generic;
using BBT_STR.Monsters;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;

namespace BBT_STR.Encounters;

/// <summary>仅供控制台调试。保持可查询，不加入任何幕的遭遇池。</summary>
public sealed class TestDanmakuEncounter : EncounterModel
{
    public override RoomType RoomType => RoomType.Monster;

    public override bool IsMock => true;

    public override IEnumerable<MonsterModel> AllPossibleMonsters =>
        [ModelDb.Monster<TestDanmakuEnemy>()];

    protected override IReadOnlyList<(MonsterModel, string?)> GenerateMonsters() =>
        [(ModelDb.Monster<TestDanmakuEnemy>().ToMutable(), null)];
}
