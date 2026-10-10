using System.Linq;
using BBT_STR.Achievements;
using HarmonyLib;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;
using MegaCrit.Sts2.Core.Entities.Players;

namespace BBT_STR.Patches;

[HarmonyPatch(typeof(AchievementConsoleCmd), nameof(AchievementConsoleCmd.Process))]
internal static class StrAchievementConsoleProcessPatch
{
    [HarmonyPrefix]
    private static bool Prefix(Player? issuingPlayer, string[] args, ref CmdResult __result)
    {
        if (args.Length < 1)
            return true;

        var op = args[0].ToLowerInvariant();
        if (op is not ("give" or "take"))
            return true;

        __result = Process(args, op);
        return false;
    }

    private static CmdResult Process(string[] args, string op)
    {
        if (args.Length < 2)
            return new CmdResult(false, "Usage: achievement give|take <name>|all");

        var token = args[1];
        if (string.Equals(token, "all", StringComparison.OrdinalIgnoreCase))
        {
            if (op == "give")
            {
                StrAchievementService.UnlockAll();
                return new CmdResult(true, "Granted all Slay the Rune achievements.");
            }

            StrAchievementService.RevokeAll();
            return new CmdResult(true, "Removed all Slay the Rune achievements.");
        }

        if (!StrAchievementCatalog.TryParse(token, out var id))
            return new CmdResult(false, $"Unknown achievement '{token}'.");

        if (op == "give")
        {
            StrAchievementService.Unlock(id, showToast: true, ignoreGameModeLock: true);
            return new CmdResult(true, $"Granted {Name(id)}.");
        }

        StrAchievementService.Revoke(id);
        return new CmdResult(true, $"Removed {Name(id)}.");
    }

    private static string Name(StrAchievementId id) =>
        StrAchievementCatalog.TryGet(id, out var def) ? def.InternalName : id.ToString();
}

[HarmonyPatch(typeof(AchievementConsoleCmd), nameof(AchievementConsoleCmd.GetArgumentCompletions))]
internal static class StrAchievementConsoleCompletePatch
{
    [HarmonyPostfix]
    private static void Postfix(string[] args, ref CompletionResult __result)
    {
        if (args.Length <= 1)
        {
            var candidates = __result.Candidates.ToList();
            if (!candidates.Contains("give", StringComparer.OrdinalIgnoreCase))
            {
                candidates.Add("give");
                candidates.Add("take");
            }

            __result.Candidates = candidates;
            return;
        }

        if (args.Length != 2)
            return;

        var op = args[0].ToLowerInvariant();
        if (op is not ("give" or "take"))
            return;

        var list = new List<string> { "all" };
        foreach (var def in StrAchievementCatalog.All)
            list.Add(def.InternalName);

        var partial = args[1];
        if (!string.IsNullOrWhiteSpace(partial))
            list = list.Where(c => c.StartsWith(partial, StringComparison.OrdinalIgnoreCase)).ToList();

        __result.Candidates = list;
        __result.Type = CompletionType.Argument;
    }
}
