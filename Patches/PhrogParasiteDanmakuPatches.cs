using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;

namespace BBT_STR.Patches;

/// <summary>原版 <see cref="PhrogParasite"/> 弹幕化：感染 <c>id=70</c>、甩动 <c>id=71</c>。</summary>
internal static class PhrogParasiteDanmakuMoves
{
    internal const int InfectDanmakuPatternId = 70;

    internal const int LashDanmakuPatternId = 71;

    internal static Task RunInfectMove(PhrogParasite phrog) =>
        DanmakuPhase.RunAsync(() => InfectAsync(phrog));

    internal static Task RunLashMove(PhrogParasite phrog) =>
        DanmakuPhase.RunAsync(() => LashAsync(phrog));

    private static Task InfectAsync(PhrogParasite phrog) =>
        DanmakuPatternResolver.RunForMoveAsync(phrog, InfectDanmakuPatternId, damagePerBullet: 0);

    private static Task LashAsync(PhrogParasite phrog) =>
        DanmakuPatternResolver.RunForMoveAsync(phrog, LashDanmakuPatternId, damagePerBullet: 0);
}

[HarmonyPatch(typeof(PhrogParasite), "InfectMove")]
internal static class PhrogParasiteInfectDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(PhrogParasite __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = PhrogParasiteDanmakuMoves.RunInfectMove(__instance);
        return false;
    }
}

[HarmonyPatch(typeof(PhrogParasite), "LashMove")]
internal static class PhrogParasiteLashDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(PhrogParasite __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = PhrogParasiteDanmakuMoves.RunLashMove(__instance);
        return false;
    }
}

[HarmonyPatch(typeof(PhrogParasite), "GenerateMoveStateMachine")]
internal static class PhrogParasiteIntentDisplayPatch
{
    private static readonly MethodInfo SetIntentsMethod =
        typeof(MoveState).GetProperty(nameof(MoveState.Intents))?.GetSetMethod(nonPublic: true)
        ?? throw new InvalidOperationException("MoveState.Intents setter is missing.");

    [HarmonyPostfix]
    private static void Postfix(ref MonsterMoveStateMachine __result)
    {
        if (__result.States.TryGetValue("INFECT_MOVE", out var infectState) && infectState is MoveState infectMove)
            SetIntents(infectMove, new PhrogInfectStatusIntent());

        if (__result.States.TryGetValue("LASH_MOVE", out var lashState) && lashState is MoveState lashMove)
            SetIntents(lashMove, new SingleAttackIntent(1), new SingleAttackIntent(5));
    }

    private static void SetIntents(MoveState move, params AbstractIntent[] intents) =>
        SetIntentsMethod.Invoke(move, [intents]);
}

/// <summary>原版 <see cref="Wriggler"/> 弹幕化：污秽啃咬 <c>id=72</c>、扭动 <c>id=73</c>。</summary>
internal static class WrigglerDanmakuMoves
{
    internal const int BiteDanmakuPatternId = 72;

    internal const int WriggleDanmakuPatternId = 73;

    internal static int GetBiteDamage() =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 7, 6);

    internal static Task RunBiteMove(Wriggler wriggler) =>
        DanmakuPhase.RunAsync(() => BiteAsync(wriggler));

    private static Task BiteAsync(Wriggler wriggler) =>
        DanmakuPatternResolver.RunForMoveAsync(wriggler, BiteDanmakuPatternId, GetBiteDamage());

    internal static Task RunWriggleMove(Wriggler wriggler) =>
        DanmakuPhase.RunAsync(() => WriggleAsync(wriggler));

    private static async Task WriggleAsync(Wriggler wriggler)
    {
        if (!wriggler.Creature.IsDead)
        {
            var entry = wriggler.Id.Entry.ToLowerInvariant();
            SfxCmd.Play($"event:/sfx/enemy/enemy_attacks/{entry}/{entry}_attack");
            _ = CreatureCmd.TriggerAnim(wriggler.Creature, "Attack", 0.15f);
        }

        await DanmakuPatternResolver.RunForMoveAsync(wriggler, WriggleDanmakuPatternId, damagePerBullet: 0);

        if (wriggler.Creature.IsDead)
            return;

        await PowerCmd.Apply<StrengthPower>(
            new ThrowingPlayerChoiceContext(),
            wriggler.Creature,
            2m,
            wriggler.Creature,
            null);
        DanmakuStrengthenCounter.Increment();
    }
}

[HarmonyPatch(typeof(Wriggler), "BiteMove")]
internal static class WrigglerBiteDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(Wriggler __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = WrigglerDanmakuMoves.RunBiteMove(__instance);
        return false;
    }
}

[HarmonyPatch(typeof(Wriggler), "WriggleMove")]
internal static class WrigglerWriggleDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(Wriggler __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        _ = targets;
        __result = WrigglerDanmakuMoves.RunWriggleMove(__instance);
        return false;
    }
}

[HarmonyPatch(typeof(Wriggler), "GenerateMoveStateMachine")]
internal static class WrigglerIntentDisplayPatch
{
    private static readonly MethodInfo SetIntentsMethod =
        typeof(MoveState).GetProperty(nameof(MoveState.Intents))?.GetSetMethod(nonPublic: true)
        ?? throw new InvalidOperationException("MoveState.Intents setter is missing.");

    [HarmonyPostfix]
    private static void Postfix(ref MonsterMoveStateMachine __result)
    {
        if (__result.States.TryGetValue("WRIGGLE_MOVE", out var wriggleState) && wriggleState is MoveState wriggleMove)
            SetIntents(wriggleMove, new BuffIntent(), new PhrogInfectStatusIntent());
    }

    private static void SetIntents(MoveState move, params AbstractIntent[] intents) =>
        SetIntentsMethod.Invoke(move, [intents]);
}
