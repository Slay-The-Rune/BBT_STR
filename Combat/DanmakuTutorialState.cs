using System.Linq;
using BBT_STR.Monsters;
using BBT_STR.Powers;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib;
using STS2RitsuLib.Data;
using STS2RitsuLib.Utils.Persistence;

namespace BBT_STR.Combat;

/// <summary>
/// 弹幕战开战挂接：常驻 TP 条与 ACT；另管存档内仅一次的 X 键减速提示。
/// </summary>
internal static class DanmakuTutorialState
{
    internal const string ModDataKey = "danmaku_tutorial";

    private static bool _profileSlowMoveHintSeen;

    private static bool _slowMoveHintEligible = true;

    internal static bool IsDanmakuCombat(ICombatState? combatState) =>
        DanmakuCombatGate.IsDanmakuCombat(combatState);

    /// <summary>本存档首次抵达弹幕战玩家第 2 回合时展示 X 键提示（仅一次）。</summary>
    internal static bool ShouldShowSlowMoveHint(ICombatState combatState, int playerTurnNumber) =>
        _slowMoveHintEligible
        && !_profileSlowMoveHintSeen
        && IsDanmakuCombat(combatState)
        && playerTurnNumber == 2;

    internal static void Register()
    {
        RitsuLibFramework.SubscribeLifecycle<RunLoadedEvent>(_ => HydrateFromActiveRun(), replayCurrentState: true);
        RitsuLibFramework.SubscribeLifecycle<RunStartedEvent>(_ => HydrateFromActiveRun(), replayCurrentState: true);
        RitsuLibFramework.SubscribeLifecycle<RunEndedEvent>(
            _ => OnRunEndedClear(),
            replayCurrentState: false);
    }

    internal static void OnDanmakuCombatStarted() => DanmakuTpBarHost.Show();

    internal static void MarkSlowMoveHintSeen()
    {
        if (_profileSlowMoveHintSeen)
            return;

        _profileSlowMoveHintSeen = true;

        try
        {
            var store = ModDataStore.For(MainFile.ModId);
            store.Modify<DanmakuTutorialPersistenceDto>(ModDataKey, dto => dto.HasSeenSlowMoveHint = true);
            store.Save(ModDataKey);
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"BBT_STR DanmakuTutorial: persist slow-move hint failed: {ex.Message}");
        }
    }

    /// <summary>弹幕战进入玩家第 2 回合后调用，消费存档内仅一次的 X 键提示资格。</summary>
    internal static void ConsumeSlowMoveHintEligibility()
    {
        if (!_slowMoveHintEligible)
            return;

        _slowMoveHintEligible = false;

        try
        {
            var store = ModDataStore.For(MainFile.ModId);
            store.Modify<DanmakuTutorialPersistenceDto>(ModDataKey, dto => dto.SlowMoveHintEligible = false);
            store.Save(ModDataKey);
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"BBT_STR DanmakuTutorial: persist slow-move eligibility failed: {ex.Message}");
        }
    }

    internal static async Task EnsureActPowerAsync(ICombatState? combatState)
    {
        if (combatState == null || !IsDanmakuCombat(combatState))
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
        _profileSlowMoveHintSeen = false;
        _slowMoveHintEligible = true;

        try
        {
            var dto = ModDataStore.For(MainFile.ModId).Get<DanmakuTutorialPersistenceDto>(ModDataKey);
            _profileSlowMoveHintSeen = dto.HasSeenSlowMoveHint;
            _slowMoveHintEligible = dto.HasSeenSlowMoveHint ? false : dto.SlowMoveHintEligible;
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
