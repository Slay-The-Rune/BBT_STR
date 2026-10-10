using System.Collections.Generic;
using System.Threading.Tasks;
using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Vfx;

namespace BBT_STR.Patches;

/// <summary>原版 <see cref="Flyconid"/> 弹幕化：易伤 <c>id=23</c>、脆弱 <c>id=24</c>、猛砸 <c>id=25</c>。</summary>
internal static class FlyconidDanmakuMoves
{
    internal const int VulnerableDanmakuPatternId = 23;

    internal const int FrailDanmakuPatternId = 24;

    internal const int SmashDanmakuPatternId = 25;

    internal static int GetSporeDamage() =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 9, 8);

    internal static int GetSmashDamage() =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 12, 11);

    internal static Task RunVulnerable(Flyconid flyconid, IReadOnlyList<Creature> targets) =>
        DanmakuPhase.RunAsync(() => VulnerableAsync(flyconid, targets));

    internal static Task RunFrail(Flyconid flyconid, IReadOnlyList<Creature> targets) =>
        DanmakuPhase.RunAsync(() => FrailAsync(flyconid, targets));

    internal static Task RunSmash(Flyconid flyconid, IReadOnlyList<Creature> targets) =>
        DanmakuPhase.RunAsync(() => SmashAsync(flyconid, targets));

    private static Task VulnerableAsync(Flyconid flyconid, IReadOnlyList<Creature> targets)
    {
        _ = targets;
        return DanmakuPatternResolver.RunForMoveAsync(flyconid, VulnerableDanmakuPatternId, damagePerBullet: 0);
    }

    private static Task FrailAsync(Flyconid flyconid, IReadOnlyList<Creature> targets)
    {
        _ = targets;
        return DanmakuPatternResolver.RunForMoveAsync(flyconid, FrailDanmakuPatternId, GetSporeDamage());
    }

    private static Task SmashAsync(Flyconid flyconid, IReadOnlyList<Creature> targets)
    {
        _ = targets;
        return DanmakuPatternResolver.RunForMoveAsync(flyconid, SmashDanmakuPatternId, GetSmashDamage());
    }
}

[HarmonyPatch(typeof(Flyconid), "VulnerableSporesMove")]
internal static class FlyconidVulnerableSporesDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(Flyconid __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = FlyconidDanmakuMoves.RunVulnerable(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(Flyconid), "FrailSporesMove")]
internal static class FlyconidFrailSporesDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(Flyconid __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = FlyconidDanmakuMoves.RunFrail(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(Flyconid), "SmashMove")]
internal static class FlyconidSmashDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(Flyconid __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = FlyconidDanmakuMoves.RunSmash(__instance, targets);
        return false;
    }
}

/// <summary>弹幕化期间挡住原版 Cast 粒子喷雾（改由可碰撞孢子承担）。</summary>
[HarmonyPatch(typeof(NFlyconidSporesVfx), "OnAnimationEvent")]
internal static class FlyconidSuppressVanillaSporesPatch
{
    [HarmonyPrefix]
    private static bool Prefix() => !DanmakuFlyconidSporeBullet.IsSuppressingVanillaSpores;
}
