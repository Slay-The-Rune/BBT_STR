using System.Linq;
using BBT_STR.Monsters;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Screens.Bestiary;
using MegaCrit.Sts2.Core.Rooms;

namespace BBT_STR.Combat;

/// <summary>
/// 判定当前 / 刚结束的战斗是否为弹幕战（<see cref="DanmakuMonsterKinds"/>）。
/// </summary>
internal static class DanmakuCombatGate
{
    /// <summary>
    /// 本场弹幕战标记：击杀后敌人会从 <see cref="ICombatState.Enemies"/> 移除，
    /// 结束钩子不能再靠存活列表判定，需依赖开战时记下的标记或 Encounter 名册。
    /// </summary>
    private static bool _danmakuCombatNoted;

    /// <summary>战斗进行中：至少一名存活弹幕敌人。</summary>
    internal static bool IsDanmakuCombat(ICombatState? combatState) =>
        combatState != null
        && combatState.Enemies.Any(enemy => enemy.IsAlive && DanmakuMonsterKinds.IsDanmakuMonster(enemy.Monster));

    /// <summary>战斗结束清理：本场曾出现弹幕怪物（含已击杀）。</summary>
    internal static bool WasDanmakuCombat(ICombatState? combatState) =>
        _danmakuCombatNoted
        || (combatState != null
            && combatState.Enemies.Any(enemy => DanmakuMonsterKinds.IsDanmakuMonster(enemy.Monster)));

    /// <summary>开战时若为弹幕战则记下，供结束清理使用。</summary>
    internal static void NoteDanmakuCombatStarted() => _danmakuCombatNoted = true;

    /// <summary>新战斗开始前清除上一场标记。</summary>
    internal static void ClearDanmakuCombatNote() => _danmakuCombatNoted = false;

    /// <summary>
    /// 是否应将怪物招式替换为弹幕阶段。
    /// 图鉴预览使用 <see cref="NullCombatState"/>，且可能与进行中的真战斗叠层，必须排除。
    /// </summary>
    internal static bool ShouldReplaceMoveWithDanmaku(MonsterModel? monster)
    {
        if (NBestiary.Instance != null)
            return false;

        var combatState = monster?.CombatState;
        if (combatState == null || !combatState.IsLiveCombat())
            return false;

        return true;
    }

    /// <summary>
    /// <see cref="CombatRoom"/> 战斗结束钩子：标记 / Encounter 名册 / 当前状态。
    /// </summary>
    internal static bool WasDanmakuCombat(CombatRoom? room)
    {
        if (room == null)
            return false;

        if (WasDanmakuCombat(CombatManager.Instance?.DebugOnlyGetState()))
            return true;

        return EncounterHasDanmakuMonster(room);
    }

    private static bool EncounterHasDanmakuMonster(CombatRoom room)
    {
        try
        {
            if (!room.Encounter.HaveMonstersBeenGenerated)
                return false;

            return room.Encounter.MonstersWithSlots
                .Any(ms => DanmakuMonsterKinds.IsDanmakuMonster(ms.Item1));
        }
        catch
        {
            return false;
        }
    }

    /// <summary>进行中的弹幕战（<see cref="CombatManager.IsInProgress"/> 且存活弹幕怪）。</summary>
    internal static bool IsDanmakuCombatInProgress()
    {
        var combatManager = CombatManager.Instance;
        if (combatManager is not { IsInProgress: true })
            return false;

        return IsDanmakuCombat(combatManager.DebugOnlyGetState());
    }
}
