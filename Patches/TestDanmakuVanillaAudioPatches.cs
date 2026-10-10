using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Audio;

namespace BBT_STR.Patches;

/// <summary>
/// 弹幕战内禁用原版玩家 / 奥斯提死亡音效与战败 BGM（见 <see cref="DanmakuVanillaAudioGate"/>）。
/// </summary>
[HarmonyPatch(typeof(SfxCmd), nameof(SfxCmd.PlayDeath), typeof(Player))]
internal static class TestDanmakuSuppressPlayerDeathSfxPatch
{
    [HarmonyPrefix]
    private static bool Prefix() => !DanmakuVanillaAudioGate.ShouldSuppressVanillaAudio();
}

[HarmonyPatch(typeof(SfxCmd), nameof(SfxCmd.PlayDeath), typeof(MonsterModel))]
internal static class TestDanmakuSuppressOstyDeathSfxPatch
{
    [HarmonyPrefix]
    private static bool Prefix(MonsterModel? monster)
    {
        if (!DanmakuVanillaAudioGate.ShouldSuppressVanillaAudio())
            return true;

        return monster is not Osty;
    }
}

[HarmonyPatch(typeof(NAudioManager), nameof(NAudioManager.PlayMusic))]
internal static class TestDanmakuSuppressDefeatMusicPatch
{
    [HarmonyPrefix]
    private static bool Prefix(string music)
    {
        if (!DanmakuVanillaAudioGate.ShouldSuppressVanillaAudio())
            return true;

        return music != DanmakuVanillaAudioGate.VanillaDefeatMusicEvent;
    }
}
