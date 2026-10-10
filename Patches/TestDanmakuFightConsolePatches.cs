using BBT_STR.Encounters;
using HarmonyLib;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Patches;

/// <summary>
/// <see cref="TestDanmakuEncounter"/> uses <c>IsValidForAct =&gt; false</c> (不进走廊池)，因此不在
/// <see cref="ModelDb.AllEncounters"/> 中；<c>fight</c> 需解析别名并补全候选。
/// </summary>
[HarmonyPatch(typeof(FightConsoleCmd), nameof(FightConsoleCmd.Process))]
internal static class TestDanmakuFightConsoleAliasPatch
{
    private static readonly HashSet<string> Aliases =
    [
        "TEST_DANMAKU_ENCOUNTER",
        "BBT_STR_TEST_DANMAKU_ENCOUNTER",
        "DANMAKU",
        "DANMAKU_TEST",
    ];

    [HarmonyPrefix]
    private static void Prefix(string[] args)
    {
        if (args.Length == 0)
            return;

        var canonicalEntry = ModelDb.GetId<TestDanmakuEncounter>().Entry;
        var token = args[0].ToUpperInvariant();
        if (Aliases.Contains(token) || token == canonicalEntry)
            args[0] = canonicalEntry;
    }
}

[HarmonyPatch(typeof(FightConsoleCmd), nameof(FightConsoleCmd.GetArgumentCompletions))]
internal static class TestDanmakuFightConsoleAutocompletePatch
{
    [HarmonyPostfix]
    private static void Postfix(Player? player, string[] args, ref CompletionResult __result)
    {
        if (args.Length > 1)
            return;

        var entry = ModelDb.GetId<TestDanmakuEncounter>().Entry;
        if (__result.Candidates.Contains(entry, StringComparer.OrdinalIgnoreCase))
            return;

        var candidates = __result.Candidates.ToList();
        candidates.Add(entry);
        candidates.Add("TEST_DANMAKU_ENCOUNTER");
        __result = new CompletionResult
        {
            Type = __result.Type,
            ArgumentContext = __result.ArgumentContext,
            Candidates = candidates,
            CommonPrefix = __result.CommonPrefix,
        };
    }
}
