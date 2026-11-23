using System.Collections.Generic;
using System.Threading.Tasks;
using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Models.Monsters;

namespace BBT_STR.Patches;

/// <summary>原版史莱姆弹幕化：冲撞 <c>id=15</c>，叶小黏液 <c>id=16</c>，叶中黏糊 / 团块 <c>id=17/18</c>，枝中黏糊 / 戳刺 <c>id=19/20</c>。</summary>
internal static class SlimeDanmakuMoves
{
    internal const int TackleDanmakuPatternId = 15;

    internal const int GoopDanmakuPatternId = 16;

    internal const int StickyDanmakuPatternId = 17;

    internal const int ClumpDanmakuPatternId = 18;

    internal const int TwigStickyDanmakuPatternId = 19;

    internal const int PokeyDanmakuPatternId = 20;

    internal static int GetLeafTackleDamage() =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 4, 3);

    internal static int GetTwigTackleDamage() =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 5, 4);

    internal static int GetLeafClumpDamage() =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 9, 8);

    internal static int GetTwigPokeyDamage() =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 12, 11);

    internal static Task RunLeafTackle(LeafSlimeS slime, IReadOnlyList<Creature> targets) =>
        RunInEncounterBox(slime, () => TackleAsync(slime, GetLeafTackleDamage()));

    internal static Task RunTwigTackle(TwigSlimeS slime, IReadOnlyList<Creature> targets) =>
        RunInEncounterBox(slime, () => TackleAsync(slime, GetTwigTackleDamage()));

    internal static Task RunLeafGoop(LeafSlimeS slime, IReadOnlyList<Creature> targets) =>
        RunInEncounterBox(slime, () => GoopAsync(slime));

    internal static Task RunLeafSticky(LeafSlimeM slime, IReadOnlyList<Creature> targets) =>
        RunInEncounterBox(slime, () => StickyAsync(slime));

    internal static Task RunLeafClump(LeafSlimeM slime, IReadOnlyList<Creature> targets) =>
        RunInEncounterBox(slime, () => ClumpAsync(slime, GetLeafClumpDamage()));

    internal static Task RunTwigSticky(TwigSlimeM slime, IReadOnlyList<Creature> targets) =>
        RunInEncounterBox(slime, () => TwigStickyAsync(slime));

    internal static Task RunTwigPokey(TwigSlimeM slime, IReadOnlyList<Creature> targets) =>
        RunInEncounterBox(slime, () => PokeyAsync(slime, GetTwigPokeyDamage()));

    /// <summary>只有史莱姆 Weak / Normal 加宽加高。飞蝇菌、蛇行扼杀者场上的史莱姆仍用默认方框。</summary>
    private static Task RunInEncounterBox(MonsterModel slime, Func<Task> body)
    {
        var config = slime.CombatState?.Encounter is SlimesWeak or SlimesNormal
            ? DanmakuArenaOpenConfig.Custom(DanmakuArena.SlimeEncounterOuterSize,
                layoutOffset: DanmakuArena.SlimeEncounterLayoutOffset)
            : DanmakuArenaOpenConfig.Default;
        return DanmakuPhase.RunAsync(body, config);
    }

    private static Task TackleAsync(MonsterModel slime, int damagePerBullet) =>
        DanmakuPatternResolver.RunForMoveAsync(slime, TackleDanmakuPatternId, damagePerBullet);

    private static Task GoopAsync(MonsterModel slime) =>
        DanmakuPatternResolver.RunForMoveAsync(slime, GoopDanmakuPatternId, damagePerBullet: 0);

    private static Task StickyAsync(MonsterModel slime) =>
        DanmakuPatternResolver.RunForMoveAsync(slime, StickyDanmakuPatternId, damagePerBullet: 0);

    private static Task ClumpAsync(MonsterModel slime, int damagePerBullet) =>
        DanmakuPatternResolver.RunForMoveAsync(slime, ClumpDanmakuPatternId, damagePerBullet);

    private static Task TwigStickyAsync(MonsterModel slime) =>
        DanmakuPatternResolver.RunForMoveAsync(slime, TwigStickyDanmakuPatternId, damagePerBullet: 0);

    private static Task PokeyAsync(MonsterModel slime, int damagePerBullet) =>
        DanmakuPatternResolver.RunForMoveAsync(slime, PokeyDanmakuPatternId, damagePerBullet);
}

[HarmonyPatch(typeof(LeafSlimeS), "TackleMove")]
internal static class LeafSlimeSTackleDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(LeafSlimeS __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = SlimeDanmakuMoves.RunLeafTackle(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(TwigSlimeS), "TackleMove")]
internal static class TwigSlimeSTackleDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(TwigSlimeS __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = SlimeDanmakuMoves.RunTwigTackle(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(LeafSlimeS), "GoopMove")]
internal static class LeafSlimeSGoopDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(LeafSlimeS __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = SlimeDanmakuMoves.RunLeafGoop(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(LeafSlimeM), "StickyShotMove")]
internal static class LeafSlimeMStickyDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(LeafSlimeM __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = SlimeDanmakuMoves.RunLeafSticky(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(LeafSlimeM), "ClumpShotMove")]
internal static class LeafSlimeMClumpDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(LeafSlimeM __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = SlimeDanmakuMoves.RunLeafClump(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(TwigSlimeM), "StickyShotMove")]
internal static class TwigSlimeMStickyDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(TwigSlimeM __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = SlimeDanmakuMoves.RunTwigSticky(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(TwigSlimeM), "ClumpShotMove")]
internal static class TwigSlimeMPokeyDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(TwigSlimeM __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = SlimeDanmakuMoves.RunTwigPokey(__instance, targets);
        return false;
    }
}
