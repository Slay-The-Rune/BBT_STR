using BBT_STR.Combat;
using BBT_STR.Events;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes;

namespace BBT_STR.Patches;

[HarmonyPatch(typeof(NGame), nameof(NGame.ReturnToMainMenu))]
internal static class DanmakuMusicReturnToMainMenuPatch
{
    [HarmonyPrefix]
    private static void Prefix()
    {
        DanmakuCombatMusic.StopForRunExit();
        MossEggTreeMusic.StopForRunExit();
    }
}
