using MegaCrit.Sts2.Core.Combat;

namespace BBT_STR.Combat;

/// <summary>
/// 弹幕战内屏蔽原版玩家 / 奥斯提死亡音效与战败 BGM，改由 Mod 演出音效接管。
/// </summary>
internal static class DanmakuVanillaAudioGate
{
    internal const string VanillaDefeatMusicEvent = "event:/temp/sfx/game_over";

    internal static bool IsDanmakuCombat() => DanmakuCombatGate.IsDanmakuCombatInProgress();

    internal static bool ShouldSuppressVanillaAudio() =>
        IsDanmakuCombat() && !DanmakuDeathGraceController.IsFinalizingVanillaLoss;
}
