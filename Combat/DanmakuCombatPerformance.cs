using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>
/// 弹幕战通用演出：首次弹幕 Move 展开战斗框、本地角色的教学提示。
/// 测试怪物专属台词见 <see cref="DanmakuTestPerformance"/>。
/// </summary>
internal static class DanmakuCombatPerformance
{
    private const string PlayerTurn2HintMultiKey = "BBT_STR_DANMAKU_TUTORIAL.player.turn2HintMulti";

    private const string ByrdonisKeysHint = "BBT_STR_DANMAKU_TUTORIAL.player.byrdonisKeys";

    private static bool _introArenaReady;

    internal static bool IsActive(ICombatState? combatState) =>
        DanmakuCombatGate.IsDanmakuCombat(combatState);

    internal static void Reset()
    {
        _introArenaReady = false;
    }

    /// <summary>首场入场演出已展开战斗框时，后续弹幕 Move 跳过重复入场动画。</summary>
    internal static bool TryConsumeIntroArena()
    {
        if (!_introArenaReady)
            return false;

        _introArenaReady = false;
        return true;
    }

    internal static void ClearIntroArena() => _introArenaReady = false;

    /// <summary>
    /// 本场第一次弹幕 Move：若入场尚未播过，在此展开战斗框。
    /// </summary>
    internal static async Task EnsureFirstDanmakuIntroAsync()
    {
        if (_introArenaReady)
            return;

        var combatState = CombatManager.Instance?.DebugOnlyGetState();
        if (combatState == null || !IsActive(combatState))
            return;

        await PlayFirstDanmakuIntroAsync(combatState);
    }

    internal static void OnTurnStarted(CombatState combatState)
    {
        // A previous turn can finish after the next room has already taken ownership.
        if (combatState.CurrentSide != CombatSide.Player || LocalContext.NetId is not ulong localId
            || !ReferenceEquals(CombatManager.Instance?.DebugOnlyGetState(), combatState))
            return;

        var player = combatState.Players.FirstOrDefault(p => p.NetId == localId);
        if (player?.PlayerCombatState == null || !player.Creature.IsAlive)
            return;

        // An ally can reach B first. Only our own pending spawn confirms we crossed A.
        if (combatState.Enemies.Any(enemy => enemy.Monster is Byrdonis))
        {
            if (!DanmakuTutorialState.ClearedByrdonisEntry
                && DanmakuCelesteSession.CurrentProgress is { PreviousRoom: "A", Room.Name: "B" } progress
                && progress.TryGetSpawnLocal(player.NetId, out _))
            {
                // TalkCmd adds a local VFX. Never enqueue a network action or delay the shared turn.
                TalkCmd.Play(MonsterModel.L10NMonsterLookup(ByrdonisKeysHint), player.Creature,
                    player.Character.SpeechBubbleColor, VfxDuration.VeryLong);
                DanmakuTutorialState.MarkByrdonisEntryCleared();
            }
            return;
        }

        if (player.PlayerCombatState.TurnNumber != 2 || !DanmakuTutorialState.CanShowVisibilityHint
            || !IsMultiplayerDanmaku(combatState) || !IsActive(combatState))
            return;

        var keys = DanmakuInput.GetSettings().ToggleSouls;
        if (keys.Count == 0)
            return;
        var hint = MonsterModel.L10NMonsterLookup(PlayerTurn2HintMultiKey);
        hint.Add("ToggleKey", DanmakuKeycap.Caption(keys));
        TalkCmd.Play(hint, player.Creature, player.Character.SpeechBubbleColor);
        DanmakuTutorialState.MarkVisibilityHintSeen();
    }

    private static bool IsMultiplayerDanmaku(ICombatState combatState)
    {
        if (RunManager.Instance?.NetService.Type.IsMultiplayer() == true)
            return true;

        return combatState.Players.Count(p => p.Creature is { IsDead: false }) > 1;
    }

    private static async Task PlayFirstDanmakuIntroAsync(ICombatState combatState)
    {
        await DanmakuArenaHost.ShowWithSoulAppearAsync();
        DanmakuPhase.ThrowIfWorkCancelled();
        if (!DanmakuPhase.IsCurrentCombat(combatState))
            return;

        await DanmakuTestPerformance.TryPlaySoulDemandLineAsync(combatState);
        DanmakuPhase.ThrowIfWorkCancelled();
        if (DanmakuPhase.IsCurrentCombat(combatState))
            _introArenaReady = true;
    }
}
