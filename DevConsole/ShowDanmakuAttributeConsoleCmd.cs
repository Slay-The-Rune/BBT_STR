using BBT_STR.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.DevConsole;

public sealed class ShowDanmakuAttributeConsoleCmd : AbstractConsoleCmd
{
    public override string CmdName => "show_attribute";

    public override string Args => "<id:string>";

    public override string Description =>
        "Show danmaku combat attributes: invtime, damage_reduction, normal_at, elite_at, boss_at, all.";

    public override bool IsNetworked => false;

    public override CmdResult Process(Player? issuingPlayer, string[] args)
    {
        if (args.Length != 1)
            return new CmdResult(false, "Usage: show_attribute <invtime|damage_reduction|normal_at|elite_at|boss_at|all>");

        var text = DanmakuCombatAttributes.Format(ResolvePlayer(issuingPlayer), DanmakuInvulnerability.ActiveHitDuration, args[0]);
        if (text.Length == 0)
            return new CmdResult(false, "Unknown attribute '" + args[0] + "'. Use invtime, damage_reduction, normal_at, elite_at, boss_at, or all.");

        return new CmdResult(true, text);
    }

    private static Player? ResolvePlayer(Player? issuingPlayer)
    {
        if (issuingPlayer != null)
            return issuingPlayer;

        var players = RunManager.Instance?.DebugOnlyGetState()?.Players;
        return players == null ? null : LocalContext.GetMe(players) ?? players.FirstOrDefault();
    }
}
