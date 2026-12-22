using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>
/// 弹幕战通用演出：首次弹幕 Move 展开战斗框、玩家第 2 回合按键提示等。
/// 测试怪物专属台词见 <see cref="DanmakuTestPerformance"/>。
/// </summary>
internal static class DanmakuCombatPerformance
{
    private const string PlayerTurn2HintKey = "BBT_STR_DANMAKU_TUTORIAL.player.turn2Hint";

    private const string PlayerTurn2HintMultiKey = "BBT_STR_DANMAKU_TUTORIAL.player.turn2HintMulti";

    private const string PlayerToggleHintKey = "BBT_STR_DANMAKU_TUTORIAL.player.toggleHint";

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

    internal static async Task OnPlayerTurnStartedAsync(ICombatState combatState)
    {
        var player = LocalContext.GetMe(combatState);
        if (player?.PlayerCombatState == null)
            return;

        if (player.PlayerCombatState.TurnNumber != 2 || !DanmakuTutorialState.CanShowControlsHint)
            return;

        var settings = DanmakuInput.GetSettings();
        var slow = settings.SlowMove.Count > 0;
        var toggle = IsMultiplayerDanmaku(combatState) && settings.ToggleSouls.Count > 0;
        if (!slow && !toggle)
            return;

        var hint = MonsterModel.L10NMonsterLookup(toggle
            ? slow ? PlayerTurn2HintMultiKey : PlayerToggleHintKey
            : PlayerTurn2HintKey);
        if (slow) hint.Add("SlowKey", DanmakuKeycap.Caption(settings.SlowMove));
        if (toggle) hint.Add("ToggleKey", DanmakuKeycap.Caption(settings.ToggleSouls));
        DanmakuTutorialState.MarkControlsHintSeen();
        await PlayPlayerLineAndWaitAsync(player.Creature, hint, player.Character.SpeechBubbleColor);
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

    private static async Task PlayPlayerLineAndWaitAsync(Creature speaker, LocString line, VfxColor color)
    {
        var bubble = TalkCmd.Play(line, speaker, color);
        if (bubble == null)
            return;

        await DanmakuFrameWait.WaitSecondsAsync((float)System.Math.Max(0.5, bubble.SecondsToDisplay));
    }
}
