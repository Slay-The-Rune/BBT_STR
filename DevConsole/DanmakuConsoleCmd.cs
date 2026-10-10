using BBT_STR.Combat;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.DevConsole;

/// <summary>寮瑰箷 pattern 璋冭瘯瑕嗙洊锛?c>dm &lt;id&gt; &lt;difficulty&gt;</c>銆?/summary>
public sealed class DanmakuConsoleCmd : AbstractConsoleCmd
{
    public override string CmdName => "dm";

    public override string Args => "<id:int> <difficulty:int>";

    public override string Description =>
        "Override the next danmaku move with (id, difficulty). Player turn only; arena inactive.";

    public override bool IsNetworked => false;

    public override CmdResult Process(Player? issuingPlayer, string[] args)
    {
        if (!CanAcceptFromIssuer(issuingPlayer))
            return SilentNoOp();

        if (!TryGetApplyContext(out _))
            return SilentNoOp();

        if (args.Length < 2)
            return Error("Usage: dm <id> <difficulty>");

        if (!int.TryParse(args[0], out var patternId) || patternId < 0)
            return Error("The first argument must be a non-negative int (pattern id).");

        if (!int.TryParse(args[1], out var difficulty) || difficulty < 0)
            return Error("The second argument must be a non-negative int (difficulty).");

        if (!DanmakuPatternRegistry.IsIdRegistered(patternId))
            return Error($"Danmaku pattern id {patternId} is not registered.");

        if (!DanmakuPatternRegistry.TryGetRunner(patternId, difficulty, out _))
        {
            var max = DanmakuPatternRegistry.GetMaxDifficulty(patternId);
            return Error(
                $"Danmaku pattern ({patternId}, {difficulty}) is not registered (maxDifficulty for id {patternId} is {max}).");
        }

        DanmakuDebugOverride.TrySet(patternId, difficulty);
        return new CmdResult(
            true,
            $"Next danmaku move will play ({patternId}, {difficulty}).");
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
