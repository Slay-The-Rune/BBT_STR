using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Rooms;

namespace BBT_STR.Combat;

/// <summary>
/// 方柱构装体重复轰击档位：不走全局强化 <c>d</c>，按本场轰击次数
/// <c>0 → 1 → 0 → 1 …</c>（对应意图循环里的两连重复轰击，弹幕为 <c>id=22</c>）。
/// </summary>
internal static class DanmakuCubexRepeaterSchedule
{
    private static int _repeaterIndex;

    internal static void Register()
    {
        CombatManager.Instance!.CombatEnded += OnCombatEnded;
    }

    /// <summary>取出本次重复轰击应播的 <c>difficulty</c>，并推进序列。</summary>
    internal static int TakeNextDifficulty()
    {
        var difficulty = _repeaterIndex % 2;
        _repeaterIndex++;
        return difficulty;
    }

    internal static void Reset() => _repeaterIndex = 0;

    private static void OnCombatEnded(CombatRoom room)
    {
        if (!DanmakuCombatGate.WasDanmakuCombat(room))
            return;

        Reset();
    }
}
