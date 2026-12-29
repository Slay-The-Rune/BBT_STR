using BBT_STR.Monsters;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Models.Monsters;

namespace BBT_STR.Combat;

/// <summary>
/// 弹幕战敌人识别：mod 怪物（<see cref="IDanmakuMonster"/>）与已 patch 的原版类型。
/// </summary>
internal static class DanmakuMonsterKinds
{
    // An individual ring owns one physical opponent, even in Punch Off.
    internal static bool NeedsOwnTurn(MonsterModel? monster) => monster is PunchConstruct;

    internal static bool IsInklet(MonsterModel? monster) =>
        monster is Inklet
        || monster?.GetType().Name.Contains("Inklet", StringComparison.Ordinal) == true;

    internal static bool IsBowlbugHeadbutt(MonsterModel? monster) =>
        monster is BowlbugRock { SpawnedThisTurn: false, NextMove.Id: "HEADBUTT_MOVE" };

    internal static bool IsSlumberingBeetle(MonsterModel? monster) => monster is SlumberingBeetle;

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
            PunchConstruct => Patches.PunchConstructPatch.Supported &&
                monster.CombatState?.Encounter is PunchConstructNormal or PunchOffEventEncounter,
            PhrogParasite => true,
            Wriggler => true,
            SnappingJaxfruit => true,
            Flyconid => true,
            Fogmog => true,
            EyeWithTeeth => true,
            Mawler => true,
            VineShambler => true,
            SlitheringStrangler => true,
            KinFollower or KinPriest => monster.CombatState?.Encounter is TheKinBoss,
            Tunneler { CombatState.Encounter: TunnelerWeak } => true,
            ThievingHopper => true,
            Myte => true,
            BowlbugRock => true,
            BowlbugEgg => true,
            BowlbugNectar => true,
            BowlbugSilk => true,
            SlumberingBeetle => true,
            SpinyToad => true,
            LouseProgenitor => true,
            Vantom => true,
            Byrdonis => true,
            Inklet => true,
            CeremonialBeast => true,
            DevotedSculptor => Patches.DevotedSculptorPatch.Supported && monster.CombatState?.Encounter is DevotedSculptorWeak,
            AxeRubyRaider => true,
            AssassinRubyRaider => true,
            BruteRubyRaider => true,
            CrossbowRubyRaider => true,
            // 追踪 / 放狗仍待设计，招式保持原版；种类仍算弹幕战，避免同场其他人结算完后掉出门闩。
            TrackerRubyRaider => true,
            _ when IsInklet(monster) => true,
            _ => false,
        };
}
