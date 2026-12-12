using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Monsters;

namespace BBT_STR.Patches;

internal static class SpinyToadDanmakuMoves
{
    internal const int LickPatternId = DanmakuSpinyToadLickPattern.PatternId;

    /// <summary>单段 14(16)。黏住后再吃一段挤压，所以基数低于原版 17(19)。</summary>
    internal static int LashDamage =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 16, 14);
}

[HarmonyPatch(typeof(SpinyToad), "LashDamage", MethodType.Getter)]
internal static class SpinyToadLashDamagePatch
{
    // 意图预加载时尚未绑定 Creature，战斗开关只在 LashMove 中检查。
    [HarmonyPostfix]
    private static void Postfix(ref int __result) => __result = SpinyToadDanmakuMoves.LashDamage;
}

[HarmonyPatch(typeof(SpinyToad), "LashMove")]
internal static class SpinyToadLashMovePatch
{
    [HarmonyPrefix]
    private static bool Prefix(SpinyToad __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        var damage = SpinyToadDanmakuMoves.LashDamage;
        __result = DanmakuPhase.RunAsync(
            () => DanmakuPatternResolver.RunForMoveAsync(__instance, SpinyToadDanmakuMoves.LickPatternId, damage));
        return false;
    }
}
