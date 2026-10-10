using BBT_STR.Equipments;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.DevConsole;

/// <summary>给予或去除一件六魂装备：<c>collection</c> / <c>co</c> <c>give|take</c> <c>&lt;color&gt;</c>。</summary>
public sealed class SoulEquipmentCollectionConsoleCmd : AbstractConsoleCmd
{
    public override string CmdName => "collection";

    public override string Args => "<give|take> <color:string>";

    public override string Description =>
        "Give or remove one soul-color item. No duplicate gives; max 3; cannot remove one you don't have.";

    public override bool IsNetworked => false;

    public override CmdResult Process(Player? issuingPlayer, string[] args) =>
        SoulEquipmentCollectionCommands.Process(issuingPlayer, args);

    public override CompletionResult GetArgumentCompletions(Player? player, string[] args)
    {
        if (SoulEquipmentCollectionCommands.TryComplete(args, out var candidates, out var prior, out var partial))
            return CompleteArgument(candidates, prior, partial);

        return new CompletionResult
        {
            Type = CompletionType.Argument,
            ArgumentContext = CmdName,
            ArgumentIndex = args.Length - 1,
            CommandPrefix = BuildPrefix(args[..^1]),
        };
    }
}

/// <summary><c>co</c> 为 <c>collection</c> 的简写。</summary>
public sealed class SoulEquipmentCollectionAliasConsoleCmd : AbstractConsoleCmd
{
    public override string CmdName => "co";

    public override string Args => "<give|take> <color:string>";

    public override string Description =>
        "Alias of collection. Give or remove one soul-color item. No duplicate gives; max 3.";

    public override bool IsNetworked => false;

    public override CmdResult Process(Player? issuingPlayer, string[] args) =>
        SoulEquipmentCollectionCommands.Process(issuingPlayer, args);

    public override CompletionResult GetArgumentCompletions(Player? player, string[] args)
    {
        if (SoulEquipmentCollectionCommands.TryComplete(args, out var candidates, out var prior, out var partial))
            return CompleteArgument(candidates, prior, partial);

        return new CompletionResult
        {
            Type = CompletionType.Argument,
            ArgumentContext = CmdName,
            ArgumentIndex = args.Length - 1,
            CommandPrefix = BuildPrefix(args[..^1]),
        };
    }
}

internal static class SoulEquipmentCollectionCommands
{
    internal static readonly string[] Actions = ["give", "take"];

    internal static readonly string[] ColorNames =
    [
        "blue",
        "cyan",
        "yellow",
        "green",
        "orange",
        "purple",
    ];

    internal static bool TryComplete(string[] args, out string[] candidates, out string[] prior, out string partial)
    {
        if (args.Length <= 1)
        {
            candidates = Actions;
            prior = [];
            partial = args.FirstOrDefault() ?? "";
            return true;
        }

        if (args.Length == 2)
        {
            candidates = ColorNames;
            prior = [args[0]];
            partial = args[1];
            return true;
        }

        candidates = [];
        prior = [];
        partial = "";
        return false;
    }

    internal static CmdResult Process(Player? issuingPlayer, string[] args)
    {
        if (!CanAcceptFromIssuer(issuingPlayer))
            return new CmdResult(false, "Host / local player only.");

        var player = issuingPlayer ?? LocalPlayer();
        if (player == null)
            return new CmdResult(false, "No active player.");

        if (args.Length < 2)
            return new CmdResult(false, "Usage: collection <give|take> <color>  (or: co <give|take> <color>)");

        var action = args[0].ToLowerInvariant();
        if (action is not ("give" or "take"))
            return new CmdResult(false, "Expected give or take.");

        if (!SoulEquipmentKinds.TryParse(args[1], out var kind))
        {
            return new CmdResult(
                false,
                $"Unknown color '{args[1]}'. Expected: {string.Join(", ", ColorNames)}.");
        }

        if (action == "give")
        {
            if (!SoulEquipmentRunState.TryGrant(player, kind, out var error))
                return new CmdResult(false, error);

            TaskHelper.RunSafely(RelicCmd.Obtain(SoulEquipmentRunState.MutableRelic(kind), player));
            return new CmdResult(true, $"Granted {kind} soul equipment.");
        }

        if (!SoulEquipmentRunState.TryTake(player, kind, out var relic, out var takeError))
            return new CmdResult(false, takeError);

        if (relic != null)
            TaskHelper.RunSafely(RelicCmd.Remove(relic));

        return new CmdResult(true, $"Removed {kind} soul equipment.");
    }

    private static bool CanAcceptFromIssuer(Player? issuingPlayer)
    {
        if (issuingPlayer == null)
            return true;

        var net = RunManager.Instance?.NetService;
        if (net == null)
            return true;

        if (!net.Type.IsMultiplayer())
            return true;

        return net.Type == NetGameType.Host;
    }

    private static Player? LocalPlayer()
    {
        var state = RunManager.Instance?.DebugOnlyGetState();
        return state?.Players.FirstOrDefault();
    }
}
