using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Rooms;

namespace BBT_STR.Combat;

/// <summary>
/// <c>dm</c> 一次性弹幕覆盖：<c>(id, difficulty)</c> 在下次进入弹幕阶段时消费；不钳制 difficulty。
/// </summary>
internal static class DanmakuDebugOverride
{
    private static (int Id, int Difficulty)? _pending;

    private static (int Id, int Difficulty)? _consumedForCurrentMove;

    internal static bool HasPending => _pending.HasValue;

    internal static void Register()
    {
        CombatManager.Instance!.CombatEnded += OnCombatEnded;
    }

    internal static bool TrySet(int patternId, int difficulty)
    {
        if (patternId < 0 || difficulty < 0)
            return false;

        if (!DanmakuPatternRegistry.IsIdRegistered(patternId))
            return false;

        if (!DanmakuPatternRegistry.TryGetRunner(patternId, difficulty, out _))
            return false;

        _pending = (patternId, difficulty);
        return true;
    }

    /// <summary>弹幕 Move 进入 <see cref="DanmakuPhase"/> 时调用：将 pending 移交为本次 Move 的覆盖。</summary>
    internal static void OnDanmakuPhaseEntering()
    {
        _consumedForCurrentMove = _pending;
        _pending = null;
    }

    /// <summary>窥视还没移交的覆盖（不消费）。招式在进弹幕阶段之前据此预备开局框或魂色。</summary>
    internal static bool TryPeekPending(out int patternId, out int difficulty)
    {
        if (_pending is not { } pending)
        {
            patternId = 0;
            difficulty = 0;
            return false;
        }

        patternId = pending.Id;
        difficulty = pending.Difficulty;
        return true;
    }

    /// <summary>窥视本次 Move 已移交的覆盖（不消费）；用于开框前调整框尺寸等。</summary>
    internal static bool TryPeekConsumed(out int patternId, out int difficulty)
    {
        if (_consumedForCurrentMove is not { } consumed)
        {
            patternId = 0;
            difficulty = 0;
            return false;
        }

        patternId = consumed.Id;
        difficulty = consumed.Difficulty;
        return true;
    }

    /// <summary>解析 pattern 时取用并清除本次 Move 覆盖。</summary>
    internal static bool TryTakeConsumed(out int patternId, out int difficulty)
    {
        if (_consumedForCurrentMove is not { } consumed)
        {
            patternId = 0;
            difficulty = 0;
            return false;
        }

        patternId = consumed.Id;
        difficulty = consumed.Difficulty;
        _consumedForCurrentMove = null;
        return true;
    }

    internal static void Clear()
    {
        _pending = null;
        _consumedForCurrentMove = null;
    }

    private static void OnCombatEnded(CombatRoom room)
    {
        if (!DanmakuCombatGate.WasDanmakuCombat(room))
            return;

        Clear();
    }
}
