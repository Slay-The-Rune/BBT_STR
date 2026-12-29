using System.Reflection;
using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;

namespace BBT_STR.Patches;

// Bind only known single-hit moves. Let the game's state machine roll the
// next intent, and keep its damage getters (including ascension modifiers).
[HarmonyPatch]
internal static class SludgeSpinnerPatch
{
    private sealed record Move(int Pattern, string Id, string Stem)
    {
        internal readonly MethodInfo? Method = AccessTools.DeclaredMethod(typeof(SludgeSpinner), Stem + "Move",
            [typeof(IReadOnlyList<Creature>)]);
        internal readonly PropertyInfo? Damage = AccessTools.DeclaredProperty(typeof(SludgeSpinner), Stem + "Damage");
    }

    private static readonly Move[] Moves =
    [
        new(SpinnerPath.Oil, "OIL_SPRAY_MOVE", "OilSpray"),
        new(SpinnerPath.Slam, "SLAM_MOVE", "Slam"),
        new(SpinnerPath.Rage, "RAGE_MOVE", "Rage"),
    ];
    internal static readonly bool Supported = Moves.All(m => m.Method?.ReturnType == typeof(Task)
        && m.Damage is { CanRead: true } && m.Damage.PropertyType == typeof(int));

    private static bool Prepare() => Supported;
    private static IEnumerable<MethodBase> TargetMethods() => Moves.Select(m => m.Method!);

    private static bool Prefix(SludgeSpinner __instance, MethodBase __originalMethod, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance) ||
            Moves.FirstOrDefault(m => m.Method == __originalMethod) is not { } move ||
            __instance.NextMove.Id != move.Id || __instance.NextMove.Intents.FirstOrDefault() is not SingleAttackIntent ||
            move.Damage!.GetValue(__instance) is not int damage) return true;
        __result = Play(__instance, move.Pattern, damage);
        return false;
    }

    private static async Task Play(SludgeSpinner enemy, int pattern, int damage)
    {
        var combat = enemy.CombatState;
        await DanmakuPhase.RunAsync(() => DanmakuPatternResolver.RunForMoveAsync(enemy, pattern, damage),
            DanmakuArenaOpenConfig.Custom(SpinnerPath.Frame));
        // Only the oil projectiles carry Weak. Rage buffs once, after all three
        // charges, including when every player dodged.
        if (pattern == SpinnerPath.Rage && await DanmakuTurnSettlementSync.WaitForHitsAsync(combat)
            && enemy.Creature.IsAlive)
            await PowerCmd.Apply<StrengthPower>(new ThrowingPlayerChoiceContext(), enemy.Creature, 3m, enemy.Creature, null);
    }
}
