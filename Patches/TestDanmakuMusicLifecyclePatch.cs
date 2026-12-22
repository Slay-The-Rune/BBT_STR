using BBT_STR.Combat;
using BBT_STR.Events;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Patches;

[HarmonyPatch]
internal static class DanmakuAudioCleanupPatch
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(NGame), nameof(NGame.ReturnToMainMenu));
        yield return AccessTools.Method(typeof(RunManager), nameof(RunManager.CleanUp));
    }

    private static void Prefix()
    {
        DanmakuDefeatMusic.Stop();
        MossEggTreeMusic.StopForRunExit();
        StrAudio.StopAll();
    }
}
