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
        Register(1, 0, new DanmakuPatternRunner(DanmakuKnifeFanBloomPattern.RunAsync));
        Register(2, 0, new DanmakuPatternRunner(DanmakuKnifeGridPattern.RunAsync));
        Register(10, 0, new DanmakuPatternRunner(DanmakuShrinkerShrinkPattern.RunAsync));
        Register(11, 0, new DanmakuPatternRunner(DanmakuShrinkerEaterPattern.RunAsync));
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
        Register(20, 0, new DanmakuPatternRunner(DanmakuSlimeGoopPattern.RunPokeyAsync));
        Register(21, 0, new DanmakuPatternRunner(DanmakuCubexRepeaterPattern.RunDifficulty0Async));
        Register(21, 1, new DanmakuPatternRunner(DanmakuCubexRepeaterPattern.RunDifficulty1Async));
        Register(22, 0, new DanmakuPatternRunner(DanmakuCubexExpelPattern.RunDifficulty0Async));
        Register(22, 1, new DanmakuPatternRunner(DanmakuCubexExpelPattern.RunDifficulty1Async));
        Register(47, 0, new DanmakuPatternRunner(DanmakuJaxEnergyOrbPattern.RunDifficulty0Async));
        Register(47, 1, new DanmakuPatternRunner(DanmakuJaxEnergyOrbPattern.RunDifficulty1Async));
        Register(23, 0, new DanmakuPatternRunner(DanmakuFlyconidSporePattern.RunVulnerableAsync));
        Register(24, 0, new DanmakuPatternRunner(DanmakuFlyconidSporePattern.RunFrailAsync));
        Register(25, 0, new DanmakuPatternRunner(DanmakuFlyconidSporePattern.RunSmashAsync));
        Register(33, 0, new DanmakuPatternRunner(DanmakuMawlerClawPattern.RunDifficulty0Async));
        Register(34, 0, new DanmakuPatternRunner(DanmakuMawlerRipPattern.RunDifficulty0Async));
        Register(36, 0, new DanmakuPatternRunner(DanmakuRubyAxeSwingPattern.RunDifficulty0Async));
        Register(36, 1, new DanmakuPatternRunner(DanmakuRubyAxeSwingPattern.RunDifficulty1Async));
        Register(37, 0, new DanmakuPatternRunner(DanmakuRubyAxeBigSwingPattern.RunDifficulty0Async));
        Register(37, 1, new DanmakuPatternRunner(DanmakuRubyAxeBigSwingPattern.RunDifficulty1Async));
        Register(38, 0, new DanmakuPatternRunner(DanmakuRubyAssassinPattern.RunDifficulty0Async));
        Register(38, 1, new DanmakuPatternRunner(DanmakuRubyAssassinPattern.RunDifficulty1Async));
        Register(39, 0, new DanmakuPatternRunner(DanmakuRubyBruteBeatPattern.RunDifficulty0Async));
        Register(39, 1, new DanmakuPatternRunner(DanmakuRubyBruteBeatPattern.RunDifficulty1Async));
        Register(40, 0, new DanmakuPatternRunner(DanmakuRubyCrossbowReloadPattern.RunDifficulty0Async));
        Register(40, 1, new DanmakuPatternRunner(DanmakuRubyCrossbowReloadPattern.RunDifficulty1Async));
        Register(41, 0, new DanmakuPatternRunner(DanmakuRubyCrossbowFirePattern.RunDifficulty0Async));
        Register(41, 1, new DanmakuPatternRunner(DanmakuRubyCrossbowFirePattern.RunDifficulty1Async));
        Register(42, 0, new DanmakuPatternRunner(DanmakuRubyTrackerTrackPattern.RunDifficulty0Async));
        Register(42, 1, new DanmakuPatternRunner(DanmakuRubyTrackerTrackPattern.RunDifficulty1Async));
        Register(43, 0, new DanmakuPatternRunner(DanmakuRubyTrackerHoundsPattern.RunDifficulty0Async));
        Register(43, 1, new DanmakuPatternRunner(DanmakuRubyTrackerHoundsPattern.RunDifficulty1Async));
        Register(70, 0, new DanmakuPatternRunner(DanmakuPhrogInfectPattern.RunDifficulty0Async));
        Register(71, 0, new DanmakuPatternRunner(DanmakuPhrogLashPattern.RunDifficulty0Async));
        Register(72, 0, new DanmakuPatternRunner(DanmakuPhrogBitePattern.RunDifficulty0Async));
        Register(73, 0, new DanmakuPatternRunner(DanmakuPhrogWrigglePattern.RunDifficulty0Async));
        Register(51, 0, new DanmakuPatternRunner(DanmakuBygoneEffigySleepPattern.RunAsync));
        Register(52, 0, new DanmakuPatternRunner(DanmakuBygoneEffigySlashPattern.RunDifficulty0Async));
        Register(52, 1, new DanmakuPatternRunner(DanmakuBygoneEffigySlashPattern.RunDifficulty1Async));
        Register(52, 2, new DanmakuPatternRunner(DanmakuBygoneEffigySlashPattern.RunDifficulty2Async));
        Register(58, 0, new DanmakuPatternRunner(DanmakuVantomInkBlotPattern.RunDifficulty0Async));
        Register(58, 1, new DanmakuPatternRunner(DanmakuVantomInkBlotPattern.RunDifficulty1Async));
        Register(58, 2, new DanmakuPatternRunner(DanmakuVantomInkBlotPattern.RunDifficulty2Async));
        Register(59, 0, new DanmakuPatternRunner(DanmakuVantomLancePattern.RunDifficulty0Async));
        Register(59, 1, new DanmakuPatternRunner(DanmakuVantomLancePattern.RunDifficulty1Async));
        Register(59, 2, new DanmakuPatternRunner(DanmakuVantomLancePattern.RunDifficulty2Async));
        Register(60, 0, new DanmakuPatternRunner(DanmakuVantomDismemberPattern.RunDifficulty0Async));
        Register(60, 1, new DanmakuPatternRunner(DanmakuVantomDismemberPattern.RunDifficulty1Async));
        Register(60, 2, new DanmakuPatternRunner(DanmakuVantomDismemberPattern.RunDifficulty2Async));
        Register(DanmakuCelesteMapPattern.PatternId, 0, new DanmakuPatternRunner(DanmakuCelesteMapPattern.RunAsync));
        Register(DanmakuCelesteMapPattern.DebugPatternId, 0, new DanmakuPatternRunner(DanmakuCelesteMapPattern.RunAsync));
        Register(999, 0, new DanmakuPatternRunner(DanmakuBlueSoulTestPattern.RunAsync));
        Register(1000, 0, new DanmakuPatternRunner(DanmakuGreenSoulTestPattern.RunAsync));
        Register(1001, 0, new DanmakuPatternRunner(DanmakuGreenSoulTestPattern.RunAsync));
    }
}
