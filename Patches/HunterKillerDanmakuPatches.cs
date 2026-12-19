using System.Reflection;
using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Models.Monsters;

namespace BBT_STR.Patches;

/// <summary>Leave the native intent tree and its RNG alone. Only replace these three move bodies.</summary>
[HarmonyPatch]
internal static class HunterKillerDanmakuPatches
{
    private static readonly string[] Names = ["GoopMove", "BiteMove", "PunctureMove"];
    internal static bool Supported { get; } = Names.All(name =>
        AccessTools.DeclaredMethod(typeof(HunterKiller), name, [typeof(IReadOnlyList<Creature>)])?.ReturnType == typeof(Task));

    private static bool Prepare() => Supported;

    private static IEnumerable<MethodBase> TargetMethods() =>
        Names.Select(name => AccessTools.DeclaredMethod(typeof(HunterKiller), name, [typeof(IReadOnlyList<Creature>)]));

    private static bool Prefix(HunterKiller __instance, MethodBase __originalMethod, ref Task __result)
    {
        if (__instance.CombatState?.Encounter is not HunterKillerNormal
            || !DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        var move = __originalMethod.Name switch
        {
            "GoopMove" => HunterKillerChase.Goop,
            "BiteMove" => HunterKillerChase.Bite,
            _ => HunterKillerChase.Puncture,
        };
        __result = RunAsync(__instance, move);
        return false;
    }

    private static async Task RunAsync(HunterKiller enemy, int move)
    {
        var goop = move == HunterKillerChase.Goop;
        var animation = goop ? "Cast" : move == HunterKillerChase.Bite ? "Attack" : "TripleAttack";
        var effect = goop ? "cast" : "attack";
        SfxCmd.Play($"event:/sfx/enemy/enemy_attacks/hunter_killer/hunter_killer_{effect}");
        await CreatureCmd.TriggerAnim(enemy.Creature, animation, goop ? 0.4f : 0.3f);
        if (!enemy.Creature.IsAlive || !DanmakuPhase.IsCurrentCombat(enemy.CombatState)) return;

        var damage = move switch
        {
            HunterKillerChase.Bite => AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 19, 17),
            HunterKillerChase.Puncture => AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 8, 7),
            _ => 0,
        };
        var layout = DanmakuDebugOverride.TryPeekPending(out _, out _)
            ? DanmakuArenaOpenConfig.Default : DanmakuArenaOpenConfig.Hunt with { HunterMove = move };
        await DanmakuPhase.RunAsync(() => DanmakuPatternResolver.RunForMoveAsync(enemy, move, damage), layout);
    }
}
