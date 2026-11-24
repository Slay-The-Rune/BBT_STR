using System.Collections.Generic;
using System.Threading.Tasks;
using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.Audio;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Patches;

/// <summary>原版 <see cref="ShrinkerBeetle"/> 弹幕化招式 patch。</summary>
internal static class ShrinkerBeetleDanmakuMoves
{
    internal const int ShrinkDanmakuPatternId = 10;

    internal const int OffenseDanmakuPatternId = 11;

    internal static int GetChompDamage() =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 8, 7);

    internal static int GetStompDamage() =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 12, 9);

    internal static Task RunShrinkMove(ShrinkerBeetle beetle, IReadOnlyList<Creature> targets) =>
        DanmakuPhase.RunAsync(() => ShrinkMoveAsync(beetle, targets));

    internal static Task RunChompMove(ShrinkerBeetle beetle, IReadOnlyList<Creature> targets) =>
        DanmakuPhase.RunAsync(() => OffenseMoveAsync(beetle, GetChompDamage()));

    internal static Task RunStompMove(ShrinkerBeetle beetle, IReadOnlyList<Creature> targets) =>
        DanmakuPhase.RunAsync(() => OffenseMoveAsync(beetle, GetStompDamage()));

    private static async Task ShrinkMoveAsync(ShrinkerBeetle beetle, IReadOnlyList<Creature> targets)
    {
        using var cast = DanmakuShrinkFractionSync.Begin(beetle.Creature);
        var entry = beetle.Id.Entry.ToLowerInvariant();
        SfxCmd.Play($"event:/sfx/enemy/enemy_attacks/{entry}/{entry}_cast");
        await CreatureCmd.TriggerAnim(beetle.Creature, "Cast", 0.5f);
        NCombatRoom.Instance?.RadialBlur(VfxPosition.Left);
        await DanmakuPatternResolver.RunForMoveAsync(beetle, ShrinkDanmakuPatternId, damagePerBullet: 0);
        await DanmakuShrinkPowerScaling.ApplyShrinkPowerAsync(
            new ThrowingPlayerChoiceContext(),
            targets,
            beetle.Creature,
            cast);
    }

    private static async Task OffenseMoveAsync(ShrinkerBeetle beetle, int damagePerBullet)
    {
        await CreatureCmd.TriggerAnim(beetle.Creature, "Attack", 0.25f);
        await DanmakuPatternResolver.RunForMoveAsync(beetle, OffenseDanmakuPatternId, damagePerBullet);
    }
}

[HarmonyPatch(typeof(RunManager), nameof(RunManager.CleanUp))]
internal static class ShrinkCancelCastsOnCleanupPatch
{
    private static void Prefix() => DanmakuShrinkFractionSync.CancelCurrentCombat();
}

[HarmonyPatch(typeof(ShrinkerBeetle), "ShrinkMove")]
internal static class ShrinkerBeetleShrinkMoveDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(ShrinkerBeetle __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = ShrinkerBeetleDanmakuMoves.RunShrinkMove(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(ShrinkerBeetle), "ChompMove")]
internal static class ShrinkerBeetleChompMoveDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(ShrinkerBeetle __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = ShrinkerBeetleDanmakuMoves.RunChompMove(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(ShrinkerBeetle), "StompMove")]
internal static class ShrinkerBeetleStompMoveDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(ShrinkerBeetle __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = ShrinkerBeetleDanmakuMoves.RunStompMove(__instance, targets);
        return false;
    }
}
