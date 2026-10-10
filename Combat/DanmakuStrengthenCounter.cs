using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Rooms;

namespace BBT_STR.Combat;

/// <summary>本场已完成的强化意图次数；每次强化 Move 结算后 +1。</summary>
internal static class DanmakuStrengthenCounter
{
    private static int _count;

    internal static int Count => _count;

    internal static void Register()
    {
        CombatManager.Instance!.CombatEnded += OnCombatEnded;
    }

    internal static void Increment() => _count++;

    internal static void Reset() => _count = 0;

    private static void OnCombatEnded(CombatRoom room)
    {
        if (!DanmakuCombatGate.WasDanmakuCombat(room))
            return;

        Reset();
    }
}
