using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Nodes.Vfx.Backgrounds;

namespace BBT_STR.Patches;

/// <summary>
/// 原版 BOSS 曲：开战会先停走廊 BGM 再播 <c>event:/music/act*_boss_*</c>。
/// 事件不在已加载 bank 里时 FMOD 报 cannot find music path，战场直接静音。
/// Steam 校验无效——bank 还在包里，只是没被加载。
/// </summary>
[HarmonyPatch(typeof(NRunMusicController), nameof(NRunMusicController.PlayCustomMusic))]
internal static class VanillaBossBgmEnsureBanksPatch
{
    [HarmonyPrefix]
    [HarmonyPriority(Priority.First)]
    private static bool Prefix(string customMusic)
    {
        if (string.IsNullOrWhiteSpace(customMusic))
            return true;

        if (VanillaActMusicBanks.EnsureEventReady(customMusic))
            return true;

        MainFile.Logger.Warn(
            $"BBT_STR: FMOD missing '{customMusic}'. Keeping current BGM instead of silencing the fight.");
        return false;
    }
}

[HarmonyPatch(typeof(NRunMusicController), nameof(NRunMusicController.UpdateMusic))]
internal static class VanillaActMusicLoadAllBanksPatch
{
    [HarmonyPrefix]
    [HarmonyPriority(Priority.First)]
    private static void Prefix() => VanillaActMusicBanks.EnsureCurrentActBanks();
}

// 背景节点先于开战接收状态通知。开战完成前，当前 FMOD 事件仍可能是没有 ringing 的走廊曲。
[HarmonyPatch(typeof(NCeremonialBeastBgVfx), "UpdateRingingSfx", typeof(CombatState))]
internal static class CeremonialBeastRingingPatch
{
    private static bool Prepare() =>
        AccessTools.DeclaredMethod(typeof(NCeremonialBeastBgVfx), "UpdateRingingSfx", [typeof(CombatState)])
            ?.ReturnType == typeof(void);

    private static bool Prefix(CombatState __0) =>
        CombatManager.Instance is { IsInProgress: true } combat && ReferenceEquals(combat.DebugOnlyGetState(), __0);
}
