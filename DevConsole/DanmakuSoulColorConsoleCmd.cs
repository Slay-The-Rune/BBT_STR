using BBT_STR.Combat;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.DevConsole;

/// <summary>灵魂颜色调试覆盖：<c>sc &lt;color&gt;</c>。</summary>
public sealed class DanmakuSoulColorConsoleCmd : AbstractConsoleCmd
{
    private static readonly string[] ColorNames =
    [
        "red",
        "blue",
        "green",
        "cyan",
        "purple",
        "orange",
        "yellow",
    ];

    public override string CmdName => "sc";

    public override string Args => "<color:string>";

    public override string Description =>
        "Override the next danmaku soul color (red/blue/green/cyan/purple/orange/yellow). Player turn only; arena inactive.";

    public override bool IsNetworked => false;

    public override CmdResult Process(Player? issuingPlayer, string[] args)
    {
        if (!CanAcceptFromIssuer(issuingPlayer))
            return SilentNoOp();

        if (!TryGetApplyContext(out _))
            return SilentNoOp();

        if (args.Length < 1)
            return Error("Usage: sc <color>");

        if (!TryParseEnum<DanmakuSoulColor>(args[0], out var color))
            return Error(
                $"Unknown soul color '{args[0]}'. Expected: {string.Join(", ", ColorNames)}.");

        DanmakuSoulColorOverride.TrySet(color);
        return new CmdResult(true, $"Next danmaku turn will use {color.ToString().ToLowerInvariant()} soul.");
    }

    public override CompletionResult GetArgumentCompletions(Player? player, string[] args)
    {
        if (args.Length <= 1)
            return CompleteArgument(ColorNames, [], args.FirstOrDefault() ?? "");

        return new CompletionResult
        {
            Type = CompletionType.Argument,
            ArgumentContext = CmdName,
            ArgumentIndex = args.Length - 1,
            CommandPrefix = BuildPrefix(args[..^1]),
        };
    }

    private static bool CanAcceptFromIssuer(Player? issuingPlayer)
    {
        if (issuingPlayer == null)
            return false;

        var net = RunManager.Instance?.NetService;
        if (net == null)
            return false;

        if (!net.Type.IsMultiplayer())
            return true;

        return net.Type == NetGameType.Host;
    }

    private static bool TryGetApplyContext(out ICombatState combatState)
    {
        combatState = null!;
        if (!CombatManager.Instance.IsInProgress)
            return false;

        var state = CombatManager.Instance.DebugOnlyGetState();
        if (state == null || !DanmakuCombatGate.IsDanmakuCombat(state))
            return false;

        if (state.CurrentSide != CombatSide.Player)
            return false;

        if (DanmakuArenaHost.IsVisible)
            return false;

        combatState = state;
        return true;
    }

    private static CmdResult SilentNoOp() => new(true, string.Empty);

    private static CmdResult Error(string message) => new(false, message);
}
