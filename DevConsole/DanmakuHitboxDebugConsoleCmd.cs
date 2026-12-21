using BBT_STR.Combat;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;

namespace BBT_STR.DevConsole;

/// <summary>碰撞箱调试开关：<c>hb</c>（hitbox）。</summary>
public class DanmakuHitboxDebugConsoleCmd : AbstractConsoleCmd
{
    public override string CmdName => "hb";

    public override string Args => "";

    public override string Description =>
        "Toggle danmaku / soul hitbox overlays (yellow bullets, white soul).";

    public override bool IsNetworked => false;

    public override CmdResult Process(Player? issuingPlayer, string[] args)
    {
        if (args.Length > 0)
            return new CmdResult(false, $"Usage: {CmdName}");

        var enabled = DanmakuHitboxDebug.Toggle();
        return new CmdResult(
            true,
            enabled ? "Hitbox debug on." : "Hitbox debug off.");
    }
}

public sealed class DanmakuHitboxConsoleCmd : DanmakuHitboxDebugConsoleCmd
{
    public override string CmdName => "hitbox";
}
