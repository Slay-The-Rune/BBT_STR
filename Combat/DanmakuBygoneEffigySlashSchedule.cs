using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Rooms;

namespace BBT_STR.Combat;

/// <summary>
/// 旧日雕像斩击档位：不走全局强化 <c>d</c>，按本场斩击次数内部指定
/// <c>0 → 1 → 2 → 1 ↔ 2</c>。
/// </summary>
internal static class DanmakuBygoneEffigySlashSchedule
{
    private static int _slashIndex;

    /// <summary>最近一次 <see cref="TakeNextDifficulty"/> 消耗的斩击序号（0-based）。</summary>
    internal static int LastTakenIndex { get; private set; } = -1;

    internal static void Register()
    {
        CombatManager.Instance!.CombatEnded += OnCombatEnded;
    }

    /// <summary>取出本次斩击应播的 <c>difficulty</c>，并推进序列。</summary>
    internal static int TakeNextDifficulty()
    {
        LastTakenIndex = _slashIndex;
        var difficulty = DifficultyForIndex(_slashIndex);
        _slashIndex++;
        return difficulty;
    }

    internal static void Reset()
    {
        _slashIndex = 0;
        LastTakenIndex = -1;
    }

    internal static int DifficultyForIndex(int slashIndex)
    {
        if (slashIndex < 0)
            throw new ArgumentOutOfRangeException(nameof(slashIndex));

        return slashIndex switch
        {
            0 => 0,
            1 => 1,
            2 => 2,
            // 之后在 d=1 与 d=2 间交替
            _ => slashIndex % 2 == 1 ? 1 : 2,
        };
    }

    private static void OnCombatEnded(CombatRoom room)
    {
        if (!DanmakuCombatGate.WasDanmakuCombat(room))
            return;

        Reset();
    }
}
