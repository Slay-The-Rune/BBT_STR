using System.Collections.Generic;
using System.Threading.Tasks;
using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Vfx;

namespace BBT_STR.Patches;

/// <summary>原版 <see cref="FuzzyWurmCrawler"/> 弹幕化招式 patch。</summary>
internal static class FuzzyWurmCrawlerDanmakuMoves
{
    internal const int AcidDanmakuPatternId = 12;

    internal static int GetAcidGoopDamage() =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 6, 4);

    internal static Task RunAcidGoop(FuzzyWurmCrawler wurm, IReadOnlyList<Creature> targets) =>
        DanmakuPhase.RunAsync(() => AcidGoopAsync(wurm, targets));

    private static async Task AcidGoopAsync(FuzzyWurmCrawler wurm, IReadOnlyList<Creature> targets)
    {
        _ = targets;
        await DanmakuPatternResolver.RunForMoveAsync(wurm, AcidDanmakuPatternId, GetAcidGoopDamage());
    }
}

[HarmonyPatch(typeof(FuzzyWurmCrawler), "AcidGoop")]
internal static class FuzzyWurmCrawlerAcidGoopDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(FuzzyWurmCrawler __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = FuzzyWurmCrawlerDanmakuMoves.RunAcidGoop(__instance, targets);
        return false;
    }
}

/// <summary>弹幕化期间挡住原版嘴喷雾 <c>TurnOnTrail</c>（否则 launch_start 会把粒子点亮）。</summary>
[HarmonyPatch(typeof(NFuzzyWurmCrawlerSpitTrailVfx), "TurnOnTrail")]
internal static class FuzzyWurmCrawlerSuppressVanillaSpitTrailPatch
{
    [HarmonyPrefix]
    private static bool Prefix() => !DanmakuFuzzyWurmAcidVisual.IsSuppressingVanillaAcid;
}

/// <summary>吸入为强化意图：结算后全局 <c>d+1</c>，本身不进弹场。</summary>
[HarmonyPatch(typeof(FuzzyWurmCrawler), "Inhale")]
internal static class FuzzyWurmCrawlerInhaleStrengthenPatch
{
    [HarmonyPostfix]
    private static void Postfix() => DanmakuStrengthenCounter.Increment();
}
