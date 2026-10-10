using BBT_STR.Equipments;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;
using MegaCrit.Sts2.Core.Entities.Players;

namespace BBT_STR.DevConsole;

/// <summary>切换六魂收集 / 建筑师 CG 调试内容：<c>debug</c>。</summary>
public sealed class SoulEquipmentDebugConsoleCmd : AbstractConsoleCmd
{
    public override string CmdName => "debug";

    public override string Args => "";

    public override string Description =>
        "Toggle Slay the Rune debug content (6 soul items, architect CG). Odd uses on, even uses off.";

    public override bool IsNetworked => false;

    public override CmdResult Process(Player? issuingPlayer, string[] args)
    {
        if (args.Length > 0)
            return new CmdResult(false, "Usage: debug");

        var enabled = SoulEquipmentDebug.Toggle();
        return new CmdResult(
            true,
            enabled
                ? "Slay the Rune debug ON (soul items + architect CG visible)."
                : "Slay the Rune debug OFF.");
    }
}
