using System.Collections.Generic;
using System.Threading.Tasks;
using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.ValueProps;

namespace BBT_STR.Patches;

/// <summary>原版 <see cref="Nibbit"/> 弹幕化：顶撞 / 犹豫斩击共用 <c>id=13</c>。</summary>
internal static class NibbitDanmakuMoves
{
    internal const int OffenseDanmakuPatternId = 13;

    internal static int GetButtDamage() =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 13, 12);

    internal static int GetSliceDamage() =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 7, 6);

    internal static int GetSliceBlock() =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.ToughEnemies, 6, 5);

    internal static Task RunButtMove(Nibbit nibbit, IReadOnlyList<Creature> targets) =>
        DanmakuPhase.RunAsync(() => OffenseMoveAsync(nibbit, GetButtDamage(), applyBlockAfter: false));

    internal static Task RunSliceMove(Nibbit nibbit, IReadOnlyList<Creature> targets) =>
        DanmakuPhase.RunAsync(() => OffenseMoveAsync(nibbit, GetSliceDamage(), applyBlockAfter: true));

    private static async Task OffenseMoveAsync(Nibbit nibbit, int damagePerBullet, bool applyBlockAfter)
    {
        await DanmakuPatternResolver.RunForMoveAsync(nibbit, OffenseDanmakuPatternId, damagePerBullet);

        if (applyBlockAfter)
            await CreatureCmd.GainBlock(nibbit.Creature, GetSliceBlock(), ValueProp.Move, null);
    }
}

[HarmonyPatch(typeof(Nibbit), "ButtMove")]
internal static class NibbitButtMoveDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(Nibbit __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = NibbitDanmakuMoves.RunButtMove(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(Nibbit), "SliceMove")]
internal static class NibbitSliceMoveDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(Nibbit __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = NibbitDanmakuMoves.RunSliceMove(__instance, targets);
        return false;
    }
}

/// <summary>哈气为强化意图：结算后全局 <c>d+1</c>，本身不进弹场。</summary>
[HarmonyPatch(typeof(Nibbit), "HissMove")]
internal static class NibbitHissStrengthenPatch
{
    [HarmonyPostfix]
    private static void Postfix() => DanmakuStrengthenCounter.Increment();
}
