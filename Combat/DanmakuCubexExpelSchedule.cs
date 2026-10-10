using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Rooms;

namespace BBT_STR.Combat;

/// <summary>
/// 方柱构装体排出档位：不走全局强化 <c>d</c>，按本场排出次数
/// <c>0 → 1 → 1 …</c>（第一次 <c>id=21 d=0</c>，之后 <c>d=1</c>）。
/// </summary>
internal static class DanmakuCubexExpelSchedule
{
    private static int _expelIndex;

    internal static void Register()
    {
        CombatManager.Instance!.CombatEnded += OnCombatEnded;
    }

    /// <summary>取出本次排出应播的 <c>difficulty</c>，并推进序列。</summary>
    internal static int TakeNextDifficulty()
    {
        var difficulty = _expelIndex == 0 ? 0 : 1;
        _expelIndex++;
        return difficulty;
    }

    internal static void Reset() => _expelIndex = 0;

    private static void OnCombatEnded(CombatRoom room)
    {
        if (!DanmakuCombatGate.WasDanmakuCombat(room))
            return;

        Reset();
    }
}
