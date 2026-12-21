using System.Linq;
using BBT_STR.Monsters;
using BBT_STR.Powers;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Runs;
using BBT_STR.Persistence;

namespace BBT_STR.Combat;

/// <summary>
/// 弹幕战开战挂接：常驻 TP 条与 ACT；按存档记录异鸟教学和联机可见性提示。
/// </summary>
internal static class DanmakuTutorialState
{
    internal static bool CanShowVisibilityHint { get; private set; } = true;

    internal static bool ClearedByrdonisEntry { get; private set; }

    internal static void MarkByrdonisEntryCleared()
    {
        if (ClearedByrdonisEntry)
            return;

        try
        {
            StrData.Tutorial.Change(dto => dto.ClearedByrdonisEntry = true);
            ClearedByrdonisEntry = true;
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"Could not save Byrdonis tutorial progress: {ex.Message}");
        }
    }

    internal static void Register()
    {
        CombatManager.Instance!.TurnStarted += DanmakuCombatPerformance.OnTurnStarted;
    }

    internal static void OnDanmakuCombatStarted() => DanmakuTpBarHost.Show();

    internal static void MarkVisibilityHintSeen()
    {
        try
        {
            StrData.Tutorial.Change(dto =>
            {
                dto.HasSeenSlowMoveHint = true;
                dto.SlowMoveHintEligible = false;
            });
            CanShowVisibilityHint = false;
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"Could not save soul visibility hint: {ex.Message}");
        }
    }

    internal static async Task EnsureActPowerAsync(ICombatState? combatState)
    {
        if (combatState == null || !DanmakuCombatGate.IsDanmakuCombat(combatState))
            return;

        var applier = combatState.Enemies.FirstOrDefault(enemy =>
            enemy.IsAlive && DanmakuMonsterKinds.IsDanmakuMonster(enemy.Monster));

        if (applier == null)
            return;

        var choiceContext = new ThrowingPlayerChoiceContext();

        foreach (var player in combatState.Players)
        {
            if (!player.Creature.IsAlive || player.Creature.GetPower<ActPower>() != null)
                continue;

            await PowerCmd.Apply<ActPower>(
                choiceContext,
                player.Creature,
                1m,
                applier,
                null);
        }
    }

    internal static void HydrateFromActiveRun()
    {
        CanShowVisibilityHint = true;
        ClearedByrdonisEntry = false;

        try
        {
            var dto = StrData.Tutorial.Value;
            ClearedByrdonisEntry = dto.ClearedByrdonisEntry;
            CanShowVisibilityHint = dto.SlowMoveHintEligible && !dto.HasSeenSlowMoveHint;
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"BBT_STR DanmakuTutorial: hydrate failed: {ex.Message}");
        }

        DanmakuTpBarHost.Detach();
    }

    internal static void OnRunEndedClear()
    {
        DanmakuTpBarHost.Detach();
    }
}
