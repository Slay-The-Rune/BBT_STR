using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;

namespace BBT_STR.Patches;

[HarmonyPatch]
internal static class LivingFogDanmakuPatches
{
    private static readonly Func<LivingFog, int>? GasDamage = Getter<LivingFog>("AdvancedGasDamage");
    private static readonly Func<LivingFog, int>? BloatDamage = Getter<LivingFog>("BloatDamage");
    private static readonly Func<LivingFog, int>? BlastDamage = Getter<LivingFog>("SuperGasBlastDamage");
    private static readonly Func<LivingFog, int>? BloatAmount = Getter<LivingFog>("BloatAmount");
    private static readonly Func<GasBomb, int>? ExplodeDamage = Getter<GasBomb>("ExplodeDamage");
    private static readonly Action<GasBomb, bool>? MarkExploded =
        AccessTools.Property(typeof(GasBomb), "HasExploded") is { SetMethod: { } setter } flag
        && flag.PropertyType == typeof(bool) ? setter.CreateDelegate<Action<GasBomb, bool>>() : null;

    private static Func<T, int>? Getter<T>(string name) =>
        AccessTools.PropertyGetter(typeof(T), name) is { } method && method.ReturnType == typeof(int)
            ? method.CreateDelegate<Func<T, int>>() : null;

    internal static bool Supported { get; } = DanmakuParallelEnemyTurnPatch.Supported
        && Move<LivingFog>("AdvancedGasMove") && Move<LivingFog>("BloatMove")
        && Move<LivingFog>("SuperGasBlastMove") && Move<GasBomb>("ExplodeMove")
        && GasDamage != null && BloatDamage != null && BlastDamage != null && BloatAmount != null
        && ExplodeDamage != null && MarkExploded != null;

    private static bool Move<T>(string name) =>
        AccessTools.Method(typeof(T), name, [typeof(IReadOnlyList<Creature>)])?.ReturnType == typeof(Task);

    private static bool Prepare() => Supported;
    private static bool Replace(MonsterModel monster) =>
        DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(monster) && monster.CombatState.Encounter is LivingFogNormal;

    private static Task Play(MonsterModel monster, int id, int damage) =>
        DanmakuPhase.RunAsync(() => DanmakuPatternResolver.RunForMoveAsync(monster, id, damage), LivingFogPlan.Opening());

    [HarmonyPrefix, HarmonyPatch(typeof(LivingFog), "AdvancedGasMove")]
    private static bool Breath(LivingFog __instance, IReadOnlyList<Creature> __0, ref Task __result)
    {
        if (!Replace(__instance)) return true;
        __result = BreathAsync(__instance, __0);
        return false;
    }

    private static async Task BreathAsync(LivingFog fog, IReadOnlyList<Creature> targets)
    {
        var combat = fog.CombatState;
        await Play(fog, LivingFogPlan.Breath, GasDamage!(fog));
        if (await DanmakuTurnSettlementSync.WaitForHitsAsync(combat) && fog.Creature.IsAlive)
            await PowerCmd.Apply<SmoggyPower>(new ThrowingPlayerChoiceContext(), targets, 1m, fog.Creature, null);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(LivingFog), "BloatMove")]
    private static bool Bloat(LivingFog __instance, ref Task __result)
    {
        if (!Replace(__instance)) return true;
        __result = BloatAsync(__instance);
        return false;
    }

    private static async Task BloatAsync(LivingFog fog)
    {
        // Summoning belongs to the move, even when dm substitutes a different attack.
        var combat = fog.CombatState;
        SfxCmd.Play(DanmakuLivingFogPattern.Sound + "summon");
        await CreatureCmd.TriggerAnim(fog.Creature, "SpawnBomb", .35f);
        for (var i = 0; i < BloatAmount!(fog) && DanmakuPhase.IsCurrentCombat(combat) && fog.Creature.IsAlive; i++)
        {
            var slot = combat.Encounter?.GetNextSlot(combat);
            if (string.IsNullOrEmpty(slot)) break;
            SfxCmd.Play(DanmakuLivingFogPattern.Sound + "minion_appear");
            await CreatureCmd.Add<GasBomb>(combat, slot);
        }
        if (DanmakuPhase.IsCurrentCombat(combat) && fog.Creature.IsAlive)
            await Play(fog, LivingFogPlan.Bloat, BloatDamage!(fog));
    }

    [HarmonyPrefix, HarmonyPatch(typeof(LivingFog), "SuperGasBlastMove")]
    private static bool Blast(LivingFog __instance, ref Task __result)
    {
        if (!Replace(__instance)) return true;
        __result = Play(__instance, LivingFogPlan.Blast, BlastDamage!(__instance));
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GasBomb), "ExplodeMove")]
    private static bool Ram(GasBomb __instance, ref Task __result)
    {
        if (!Replace(__instance)) return true;
        __result = RamAsync(__instance);
        return false;
    }

    private static async Task RamAsync(GasBomb bomb)
    {
        var combat = bomb.CombatState;
        MarkExploded!(bomb, true);
        await Play(bomb, LivingFogPlan.Ram, ExplodeDamage!(bomb));
        // Keep the attacker addressable until the last peer's hit has settled.
        if (await DanmakuTurnSettlementSync.WaitForHitsAsync(combat) && !bomb.Creature.IsDead)
            await CreatureCmd.Kill(bomb.Creature);
    }
}
