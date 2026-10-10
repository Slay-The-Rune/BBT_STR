using BBT_STR.Monsters;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;

namespace BBT_STR.Combat;

/// <summary>
/// 弹幕战敌人识别：mod 怪物（<see cref="IDanmakuMonster"/>）与已 patch 的原版类型。
/// </summary>
internal static class DanmakuMonsterKinds
{
    internal static bool IsDanmakuMonster(MonsterModel? monster) =>
        monster switch
        {
            null => false,
            IDanmakuMonster => true,
            ShrinkerBeetle => true,
            SkulkingColony => true,
            FuzzyWurmCrawler => true,
            Nibbit => true,
            LeafSlimeS => true,
            TwigSlimeS => true,
            LeafSlimeM => true,
            TwigSlimeM => true,
            BygoneEffigy => true,
            CubexConstruct => true,
            PhrogParasite => true,
            Wriggler => true,
            SnappingJaxfruit => true,
            Flyconid => true,
            Mawler => true,
            AxeRubyRaider => true,
            AssassinRubyRaider => true,
            BruteRubyRaider => true,
            CrossbowRubyRaider => true,
            TrackerRubyRaider => true,
            Vantom => true,
            Byrdonis => true,
            _ => false,
        };
}
