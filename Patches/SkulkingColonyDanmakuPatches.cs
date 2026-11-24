using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.Audio;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models.Monsters;

namespace BBT_STR.Patches;

/// <summary>原版 <see cref="SkulkingColony"/> 弹幕化招式 patch（逐步接入）。</summary>
internal static class SkulkingColonyDanmakuMoves
{
    internal const int SmashDanmakuPatternId = 3;

    internal const int SmashDamage = 8;

    internal static Task RunSmashMove(SkulkingColony colony, IReadOnlyList<Creature> targets) =>
        DanmakuPhase.RunAsync(() => SmashMoveAsync(colony, targets));

    private static async Task SmashMoveAsync(SkulkingColony colony, IReadOnlyList<Creature> targets)
    {
        _ = targets;

        await CreatureCmd.TriggerAnim(colony.Creature, "AttackHeavy", 0.25f);
        SfxCmd.Play("event:/sfx/enemy/enemy_attacks/skulking_colony/skulking_colony_kick");
        await DanmakuPatternResolver.RunForMoveAsync(colony, SmashDanmakuPatternId, SmashDamage);
    }
}

[HarmonyPatch(typeof(SkulkingColony), "ZoomMove")]
internal static class SkulkingColonyZoomMoveDanmakuPatch
{
    private sealed class ZoomCounter
    {
        internal int Value;
    }

    private static readonly ConditionalWeakTable<SkulkingColony, ZoomCounter> ZoomInvocationCount = new();

    [HarmonyPrefix]
    private static bool Prefix(SkulkingColony __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        if (!ZoomInvocationCount.TryGetValue(__instance, out var counter))
        {
            counter = new ZoomCounter();
            ZoomInvocationCount.Add(__instance, counter);
        }

        var invocations = counter.Value;
        counter.Value = invocations + 1;

        // 招式 A（首次 Zoom）→ id=3 空占位（立刻结束；没有 ColonShatter）。招式 B（第二次 Zoom）暂走原版，待 id=4。
        if (invocations % 2 != 0)
            return true;

        __result = SkulkingColonyDanmakuMoves.RunSmashMove(__instance, targets);
        return false;
    }
}
