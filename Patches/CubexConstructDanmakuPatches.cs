using System.Collections.Generic;
using System.Threading.Tasks;
using BBT_STR.Combat;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.Vfx;

namespace BBT_STR.Patches;

/// <summary>
/// 原版 <see cref="CubexConstruct"/> 弹幕化：重复轰击绑 <c>id=22</c>，排出绑 <c>id=21</c>。
/// 档位不走全局强化 <c>d</c>：重复轰击由 <see cref="DanmakuCubexRepeaterSchedule"/>
/// <c>0 → 1 → 0 → 1 …</c>；排出由 <see cref="DanmakuCubexExpelSchedule"/>
/// <c>0 → 1 → 1 …</c>。蓄能保持原版（无弹幕、不推进全局 d）。
/// </summary>
internal static class CubexConstructDanmakuMoves
{
    internal const int RepeaterDanmakuPatternId = 22;

    internal const int ExpelDanmakuPatternId = 21;

    private const string ChargedLoopSfx =
        "event:/sfx/enemy/enemy_attacks/cubex_construct/cubex_construct_charge_attack";

    internal static int GetBlastDamage() =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 8, 7);

    internal static int GetExpelDamage() =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 6, 5);

    internal static Task RunRepeaterBlastMove(CubexConstruct cubex, IReadOnlyList<Creature> targets) =>
        DanmakuPhase.RunAsync(() => RepeaterBlastAsync(cubex, targets));

    private static async Task RepeaterBlastAsync(CubexConstruct cubex, IReadOnlyList<Creature> targets)
    {
        _ = targets;

        SfxCmd.SetParam(ChargedLoopSfx, "loop", 1f);

        if (DanmakuDebugOverride.TryTakeConsumed(out var overrideId, out var overrideDifficulty))
        {
            var overrideRunner = DanmakuPatternResolver.ResolveRunner(overrideId, overrideDifficulty);
            await overrideRunner(cubex, GetBlastDamage());
        }
        else
        {
            var difficulty = DanmakuCubexRepeaterSchedule.TakeNextDifficulty();
            var runner = DanmakuPatternResolver.ResolveRunner(RepeaterDanmakuPatternId, difficulty);
            await runner(cubex, GetBlastDamage());
        }

        SfxCmd.SetParam(ChargedLoopSfx, "loop", 0f);

        if (!cubex.Creature.IsDead)
        {
            await PowerCmd.Apply<StrengthPower>(
                new ThrowingPlayerChoiceContext(),
                cubex.Creature,
                2m,
                cubex.Creature,
                null);
        }
    }

    internal static Task RunExpelBlastMove(CubexConstruct cubex, IReadOnlyList<Creature> targets) =>
        DanmakuPhase.RunAsync(() => ExpelBlastAsync(cubex, targets));

    private static async Task ExpelBlastAsync(CubexConstruct cubex, IReadOnlyList<Creature> targets)
    {
        _ = targets;

        SfxCmd.SetParam(ChargedLoopSfx, "loop", 1f);

        if (DanmakuDebugOverride.TryTakeConsumed(out var overrideId, out var overrideDifficulty))
        {
            var overrideRunner = DanmakuPatternResolver.ResolveRunner(overrideId, overrideDifficulty);
            await overrideRunner(cubex, GetExpelDamage());
        }
        else
        {
            var difficulty = DanmakuCubexExpelSchedule.TakeNextDifficulty();
            var runner = DanmakuPatternResolver.ResolveRunner(ExpelDanmakuPatternId, difficulty);
            await runner(cubex, GetExpelDamage());
        }

        SfxCmd.SetParam(ChargedLoopSfx, "loop", 0f);
    }
}

[HarmonyPatch(typeof(CubexConstruct), "RepeaterBlastMove")]
internal static class CubexConstructRepeaterBlastDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(CubexConstruct __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = CubexConstructDanmakuMoves.RunRepeaterBlastMove(__instance, targets);
        return false;
    }
}

[HarmonyPatch(typeof(CubexConstruct), "ExpelBlastMove")]
internal static class CubexConstructExpelBlastDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(CubexConstruct __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = CubexConstructDanmakuMoves.RunExpelBlastMove(__instance, targets);
        return false;
    }
}

/// <summary>弹幕激光期间，把原版激光延伸目标钉在局部水平轴上。</summary>
[HarmonyPatch(typeof(NLaserVfx), nameof(NLaserVfx.ExtendLaser))]
internal static class CubexConstructLaserHorizontalPatch
{
    [HarmonyPrefix]
    private static void Prefix(NLaserVfx __instance, ref Vector2 targetPos)
    {
        if (!DanmakuCubexLaserBullet.ForceHorizontalLaser)
            return;

        __instance.GlobalRotation = 0f;
        targetPos = new Vector2(targetPos.X, 0f);
    }
}

/// <summary>排出开火期间挡住原版 <c>laser_end</c> 收回，让细束撑满设定时长。</summary>
[HarmonyPatch(typeof(NLaserVfx), nameof(NLaserVfx.RetractLaser))]
internal static class CubexConstructLaserRetractHoldPatch
{
    [HarmonyPrefix]
    private static bool Prefix() => !DanmakuCubexLaserBullet.HoldLaserExtended;
}
