using System.Collections.Generic;
using System.Threading.Tasks;
using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Monsters;

namespace BBT_STR.Patches;

/// <summary>
/// 原版墨宝刺击进弹幕 <c>id=30</c> <c>d=0</c>。旋风 / 凝视仍走原版，本补丁不注册 <c>id=31/32</c>。
/// 没有独立 mod 怪物。伤害沿用刺击 3（致命敌人 4），弹幕侧用结算组盖过「每发都扣满伤」。
/// </summary>
internal static class InkletDanmakuMoves
{
    internal static int JabDamage =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 4, 3);

    internal static Task RunJab(Inklet inklet, IReadOnlyList<Creature> targets)
    {
        _ = targets;
        // 同步占列，赶在并行的另一只墨宝进入时间轴之前。
        DanmakuInkletColumns.Claim(inklet, DanmakuInkletJabPattern.PatternId);
        return RunJabAsync(inklet);
    }

    private static async Task RunJabAsync(Inklet inklet)
    {
        try
        {
            await DanmakuPhase.RunAsync(() =>
                DanmakuPatternResolver.RunForMoveAsync(
                    inklet,
                    DanmakuInkletJabPattern.PatternId,
                    JabDamage));
        }
        finally
        {
            DanmakuInkletColumns.Release(inklet);
        }
    }
}

[HarmonyPatch(typeof(Inklet), "JabMove")]
internal static class InkletJabMoveDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(Inklet __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = InkletDanmakuMoves.RunJab(__instance, targets);
        return false;
    }
}
