using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>弹幕战卡牌与 <see cref="DanmakuTensionPoints"/> 的桥接。</summary>
internal static class DanmakuTpCardSupport
{
    internal static bool IsTpBarActive => DanmakuTpBarHost.TpBar != null;

    internal static bool IsMultiplayerCombat =>
        RunManager.Instance?.NetService.Type.IsMultiplayer() == true && IsTpBarActive;

    internal static bool HasEnoughTp(float percent, Player? player = null) =>
        DanmakuTensionPoints.GetInternal(ResolveNetId(player))
            >= percent * DanmakuTensionPoints.InternalPerPercent - 0.001f;

    internal static void SpendTpPercent(float percent, Player? player = null) =>
        DanmakuTensionPoints.RemovePercent(percent, ResolveNetId(player));

    internal static void GainTpPercent(float percent, Player? player = null) =>
        DanmakuTensionPoints.AddPercent(percent, ResolveNetId(player));

    private static ulong? ResolveNetId(Player? player) => player?.NetId ?? LocalContext.NetId;
}
