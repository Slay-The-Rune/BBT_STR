using System.Collections.Generic;
using BBT_STR.Combat.Patterns;

namespace BBT_STR.Combat;

/// <summary>
/// 全局 <c>(id, difficulty) → runner</c> 注册表；每个 <c>id</c> 记录 <see cref="GetMaxDifficulty"/>。
/// </summary>
internal static class DanmakuPatternRegistry
{
    private static readonly Dictionary<(int Id, int Difficulty), DanmakuPatternRunner> Runners = [];

    private static readonly Dictionary<int, int> MaxDifficultyById = [];

    internal static void Register()
    {
        Runners.Clear();
        MaxDifficultyById.Clear();
        RegisterBuiltIn();
    }

    internal static void Register(int id, int difficulty, DanmakuPatternRunner runner)
    {
        if (id < 0)
            throw new ArgumentOutOfRangeException(nameof(id), id, "Pattern id must be non-negative.");

        if (difficulty < 0)
            throw new ArgumentOutOfRangeException(nameof(difficulty), difficulty, "Pattern difficulty must be non-negative.");

        ArgumentNullException.ThrowIfNull(runner);

        var key = (id, difficulty);
        if (Runners.ContainsKey(key))
            throw new InvalidOperationException($"Danmaku pattern ({id}, {difficulty}) is already registered.");

        Runners[key] = runner;

        if (!MaxDifficultyById.TryGetValue(id, out var currentMax) || difficulty > currentMax)
            MaxDifficultyById[id] = difficulty;
    }

    internal static bool TryGetRunner(int id, int difficulty, out DanmakuPatternRunner runner) =>
        Runners.TryGetValue((id, difficulty), out runner!);

    internal static bool IsIdRegistered(int id) => MaxDifficultyById.ContainsKey(id);

    internal static int GetMaxDifficulty(int id) =>
        MaxDifficultyById.TryGetValue(id, out var max) ? max : -1;

    private static void RegisterBuiltIn()
    {
        DanmakuKinTurn.RegisterPreviews();
        Register(1, 0, new DanmakuPatternRunner(DanmakuKnifeFanBloomPattern.RunAsync));
        Register(2, 0, new DanmakuPatternRunner(DanmakuKnifeGridPattern.RunAsync));
        Register(10, 0, new DanmakuPatternRunner(DanmakuShrinkerShrinkPattern.RunAsync));
        Register(11, 0, new DanmakuPatternRunner(DanmakuShrinkerEaterPattern.RunAsync));
        // id=3 空占位，不是已实现的践踏。Runner 立刻结束，没有子弹。
        // DanmakuColonShatterPattern 没有 .cs（过期 uid 已删），不要写进这张表。
        Register(3, 0, new DanmakuPatternRunner(DanmakuColonStompPattern.RunAsync));
        Register(12, 0, new DanmakuPatternRunner(DanmakuFuzzyWurmAcidPattern.RunDifficulty0Async));
        Register(12, 1, new DanmakuPatternRunner(DanmakuFuzzyWurmAcidPattern.RunDifficulty1Async));
        Register(13, 0, new DanmakuPatternRunner(DanmakuNibbitButtPattern.RunDifficulty0Async));
        Register(13, 1, new DanmakuPatternRunner(DanmakuNibbitButtPattern.RunDifficulty1Async));
        Register(15, 0, new DanmakuPatternRunner(DanmakuSlimeTacklePattern.RunAsync));
        Register(16, 0, new DanmakuPatternRunner(DanmakuSlimeGoopPattern.RunAsync));
        Register(17, 0, new DanmakuPatternRunner(DanmakuSlimeGoopPattern.RunStickyAsync));
        Register(18, 0, new DanmakuPatternRunner(DanmakuSlimeGoopPattern.RunClumpAsync));
        Register(19, 0, new DanmakuPatternRunner(DanmakuSlimeGoopPattern.RunTwigStickyAsync));
        Register(20, 0, new DanmakuPatternRunner(DanmakuSlimeTacklePattern.RunPokeyAsync));
        Register(21, 0, new DanmakuPatternRunner(DanmakuCubexRepeaterPattern.RunDifficulty0Async));
        Register(21, 1, new DanmakuPatternRunner(DanmakuCubexRepeaterPattern.RunDifficulty1Async));
        Register(22, 0, new DanmakuPatternRunner(DanmakuCubexExpelPattern.RunDifficulty0Async));
        Register(22, 1, new DanmakuPatternRunner(DanmakuCubexExpelPattern.RunDifficulty1Async));
        Register(47, 0, new DanmakuPatternRunner(DanmakuJaxEnergyOrbPattern.RunDifficulty0Async));
        Register(47, 1, new DanmakuPatternRunner(DanmakuJaxEnergyOrbPattern.RunDifficulty1Async));
        Register(23, 0, new DanmakuPatternRunner(DanmakuFlyconidSporePattern.RunVulnerableAsync));
        Register(24, 0, new DanmakuPatternRunner(DanmakuFlyconidSporePattern.RunFrailAsync));
        Register(25, 0, new DanmakuPatternRunner(DanmakuFlyconidSporePattern.RunSmashAsync));
        Register(27, 0, new DanmakuPatternRunner(DanmakuFogmogIntroPattern.RunAsync));
        Register(27, 1, new DanmakuPatternRunner(DanmakuFogmogChargePattern.RunDifficulty1Async));
        Register(27, 2, new DanmakuPatternRunner(DanmakuFogmogChargePattern.RunDifficulty2Async));
        Register(27, 3, new DanmakuPatternRunner(DanmakuFogmogChargePattern.RunDifficulty3Async));
        Register(28, 0, new DanmakuPatternRunner(DanmakuFogmogPongPattern.RunDifficulty0Async));
        Register(28, 1, new DanmakuPatternRunner(DanmakuFogmogFogPattern.RunDifficulty1Async));
        Register(28, 2, new DanmakuPatternRunner(DanmakuFogmogFogPattern.RunDifficulty2Async));
        Register(28, 3, new DanmakuPatternRunner(DanmakuFogmogFogPattern.RunDifficulty3Async));
        Register(33, 0, new DanmakuPatternRunner(DanmakuMawlerClawPattern.RunDifficulty0Async));
        Register(34, 0, new DanmakuPatternRunner(DanmakuMawlerRipPattern.RunDifficulty0Async));
        Register(DanmakuBowlbugHeadbuttPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuBowlbugHeadbuttPattern.RunAsync));
        Register(DanmakuBowlbugBitePattern.PatternId, 0, new DanmakuPatternRunner(DanmakuBowlbugBitePattern.RunAsync));
        Register(DanmakuBowlbugHoneyPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuBowlbugHoneyPattern.RunAsync));
        Register(DanmakuBowlbugSpitPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuBowlbugSpitPattern.RunAsync));
        Register(DanmakuSlumberingBeetleSnorePattern.PatternId, 0, new DanmakuPatternRunner(DanmakuSlumberingBeetleSnorePattern.RunAsync));
        Register(DanmakuSlumberingBeetleRollPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuSlumberingBeetleRollPattern.RunAsync));
        Register(DanmakuVineShamblerSwipePattern.PatternId, 0, new DanmakuPatternRunner(DanmakuVineShamblerSwipePattern.RunDifficulty0Async));
        Register(DanmakuVineShamblerGraspingVinesPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuVineShamblerGraspingVinesPattern.RunDifficulty0Async));
        Register(DanmakuVineShamblerChompPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuVineShamblerChompPattern.RunDifficulty0Async));
        Register(DanmakuSlitheringStranglerConstrictPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuSlitheringStranglerConstrictPattern.RunDifficulty0Async));
        Register(DanmakuSlitheringStranglerThwackPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuSlitheringStranglerThwackPattern.RunDifficulty0Async));
        Register(DanmakuSlitheringStranglerLashPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuSlitheringStranglerLashPattern.RunDifficulty0Async));
        Register(70, 0, new DanmakuPatternRunner(DanmakuPhrogInfectPattern.RunDifficulty0Async));
        Register(71, 0, new DanmakuPatternRunner(DanmakuPhrogLashPattern.RunDifficulty0Async));
        Register(72, 0, new DanmakuPatternRunner(DanmakuPhrogBitePattern.RunDifficulty0Async));
        Register(73, 0, new DanmakuPatternRunner(DanmakuPhrogWrigglePattern.RunDifficulty0Async));
        Register(DanmakuInkletPattern.JabPatternId, 0, new DanmakuPatternRunner(DanmakuInkletPattern.RunAsync));
        Register(DanmakuInkletPattern.WhirlwindPatternId, 0, new DanmakuPatternRunner(DanmakuInkletPattern.RunAsync));
        foreach (var pattern in new[] { DanmakuExoskeletonScore.SkitterId, DanmakuExoskeletonScore.MandiblesId })
        {
            Register(pattern, 0, (enemy, damage) => DanmakuExoskeletonPattern.PreviewAsync(enemy, damage, pattern, 0));
            Register(pattern, 1, (enemy, damage) => DanmakuExoskeletonPattern.PreviewAsync(enemy, damage, pattern, 1));
        }
        Register(51, 0, new DanmakuPatternRunner(DanmakuBygoneEffigySleepPattern.RunAsync));
        Register(52, 0, new DanmakuPatternRunner(DanmakuBygoneEffigySlashPattern.RunDifficulty0Async));
        Register(52, 1, new DanmakuPatternRunner(DanmakuBygoneEffigySlashPattern.RunDifficulty1Async));
        Register(52, 2, new DanmakuPatternRunner(DanmakuBygoneEffigySlashPattern.RunDifficulty2Async));
        Register(58, 0, new DanmakuPatternRunner(DanmakuVantomInkBlotPattern.RunDifficulty0Async));
        Register(58, 1, new DanmakuPatternRunner(DanmakuVantomInkBlotPattern.RunDifficulty1Async));
        Register(58, 2, new DanmakuPatternRunner(DanmakuVantomInkBlotPattern.RunDifficulty2Async));
        Register(59, 0, new DanmakuPatternRunner(DanmakuVantomLancePattern.RunDifficulty0Async));
        Register(59, 1, new DanmakuPatternRunner(DanmakuVantomLancePattern.RunDifficulty1Async));
        Register(60, 0, new DanmakuPatternRunner(DanmakuVantomDismemberPattern.RunDifficulty0Async));
        Register(60, 1, new DanmakuPatternRunner(DanmakuVantomDismemberPattern.RunDifficulty1Async));
        Register(DanmakuCelesteMapPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuCelesteMapPattern.RunAsync));
        Register(DanmakuCelesteMapPattern.DebugPatternId, 0, new DanmakuPatternRunner(DanmakuCelesteMapPattern.RunAsync));
        Register(999, 0, new DanmakuPatternRunner(DanmakuBlueSoulTestPattern.RunAsync));
        Register(1000, 0, new DanmakuPatternRunner(DanmakuGreenSoulTestPattern.RunAsync));
        Register(1001, 0, new DanmakuPatternRunner(DanmakuGreenSoulTestPattern.RunAsync));
        Register(DanmakuOrangeSoulTestPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuOrangeSoulTestPattern.RunAsync));
        Register(DanmakuPurpleSoulGameplay.RailsPatternId, 0, new DanmakuPatternRunner(DanmakuPurpleSoulTestPattern.RunRailsAsync));
        Register(DanmakuPurpleSoulGameplay.GridPatternId, 0, new DanmakuPatternRunner(DanmakuPurpleSoulTestPattern.RunGridAsync));
        Register(DanmakuCeremonialBeastPlowPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuCeremonialBeastPlowPattern.RunDifficulty0Async));
        Register(DanmakuCeremonialBeastPlowPattern.PatternId, 1, new DanmakuPatternRunner(DanmakuCeremonialBeastPlowPattern.RunDifficulty1Async));
        Register(DanmakuCeremonialBeastPlowPattern.PatternId, 2, new DanmakuPatternRunner(DanmakuCeremonialBeastPlowPattern.RunDifficulty2Async));
        Register(DanmakuCeremonialBeastPlowPattern.PatternId, 3, new DanmakuPatternRunner(DanmakuCeremonialBeastPlowPattern.RunDifficulty3Async));
        Register(DanmakuCeremonialBeastCryPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuCeremonialBeastCryPattern.RunDifficulty0Async));
        Register(DanmakuCeremonialBeastCryPattern.PatternId, 1, new DanmakuPatternRunner(DanmakuCeremonialBeastCryPattern.RunDifficulty1Async));
        Register(DanmakuCeremonialBeastStompPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuCeremonialBeastStompPattern.RunDifficulty0Async));
        Register(DanmakuCeremonialBeastStompPattern.PatternId, 1, new DanmakuPatternRunner(DanmakuCeremonialBeastStompPattern.RunDifficulty1Async));
        Register(DanmakuCeremonialBeastCrushPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuCeremonialBeastCrushPattern.RunDifficulty0Async));
        Register(DanmakuCeremonialBeastCrushPattern.PatternId, 1, new DanmakuPatternRunner(DanmakuCeremonialBeastCrushPattern.RunDifficulty1Async));
        Register(DanmakuRubyRaiderSwingPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuRubyRaiderSwingPattern.RunDifficulty0Async));
        Register(DanmakuRubyRaiderSwingPattern.PatternId, 1, new DanmakuPatternRunner(DanmakuRubyRaiderSwingPattern.RunDifficulty1Async));
        Register(DanmakuRubyRaiderKillshotPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuRubyRaiderKillshotPattern.RunDifficulty0Async));
        Register(DanmakuRubyRaiderKillshotPattern.PatternId, 1, new DanmakuPatternRunner(DanmakuRubyRaiderKillshotPattern.RunDifficulty1Async));
        Register(DanmakuRubyRaiderBeatPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuRubyRaiderBeatPattern.RunDifficulty0Async));
        Register(DanmakuRubyRaiderBeatPattern.PatternId, 1, new DanmakuPatternRunner(DanmakuRubyRaiderBeatPattern.RunDifficulty1Async));
        Register(DanmakuRubyRaiderReloadPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuRubyRaiderReloadPattern.RunDifficulty0Async));
        Register(DanmakuRubyRaiderReloadPattern.PatternId, 1, new DanmakuPatternRunner(DanmakuRubyRaiderReloadPattern.RunDifficulty1Async));
        Register(DanmakuRubyRaiderFirePattern.PatternId, 0, new DanmakuPatternRunner(DanmakuRubyRaiderFirePattern.RunDifficulty0Async));
        Register(DanmakuRubyRaiderFirePattern.PatternId, 1, new DanmakuPatternRunner(DanmakuRubyRaiderFirePattern.RunDifficulty1Async));
        Register(DanmakuRubyRaiderTrackPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuRubyRaiderTrackPattern.RunDifficulty0Async));
        Register(DanmakuRubyRaiderTrackPattern.PatternId, 1, new DanmakuPatternRunner(DanmakuRubyRaiderTrackPattern.RunDifficulty1Async));
        Register(DanmakuRubyRaiderHoundPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuRubyRaiderHoundPattern.RunDifficulty0Async));
        Register(DanmakuRubyRaiderHoundPattern.PatternId, 1, new DanmakuPatternRunner(DanmakuRubyRaiderHoundPattern.RunDifficulty1Async));
        Register(DanmakuTunnelerBitePattern.PatternId, 0, new DanmakuPatternRunner(DanmakuTunnelerBitePattern.RunAsync));
        Register(DanmakuTunnelerFromBelowPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuTunnelerFromBelowPattern.RunAsync));
        Register(DanmakuSpinyToadExplosionPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuSpinyToadExplosionPattern.RunAsync));
        Register(HunterKillerChase.Goop, 0, DanmakuHunterKillerPattern.GoopAsync);
        Register(HunterKillerChase.Bite, 0, DanmakuHunterKillerPattern.BiteAsync);
        Register(HunterKillerChase.Puncture, 0, DanmakuHunterKillerPattern.PunctureAsync);
        Register(DanmakuHopperTheftPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuHopperTheftPattern.RunAsync));
        Register(DanmakuHopperHatPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuHopperHatPattern.RunAsync));
        Register(DanmakuHopperNabPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuHopperNabPattern.RunAsync));
        Register(DanmakuMyteToxicPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuMyteToxicPattern.RunAsync));
        Register(DanmakuMyteToxicPattern.PatternId, 1, new DanmakuPatternRunner(DanmakuMyteToxicPattern.RunReinforcedAsync));
        Register(DanmakuMyteBitePattern.PatternId, 0, new DanmakuPatternRunner(DanmakuMyteBitePattern.RunAsync));
        Register(DanmakuMyteBitePattern.PatternId, 1, new DanmakuPatternRunner(DanmakuMyteBitePattern.RunReinforcedAsync));
        Register(DanmakuMyteSuckPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuMyteSuckPattern.RunAsync));
        Register(DanmakuMyteSuckPattern.PatternId, 1, new DanmakuPatternRunner(DanmakuMyteSuckPattern.RunReinforcedAsync));
        Register(DanmakuLouseWebPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuLouseWebPattern.RunAsync));
        Register(DanmakuLousePouncePattern.PatternId, 0, new DanmakuPatternRunner(DanmakuLousePouncePattern.RunAsync));
        Register(DanmakuSpinyToadLickPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuSpinyToadLickPattern.RunDifficulty0Async));
    }
}
