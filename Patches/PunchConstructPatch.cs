using System.Reflection;
using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.ValueProps;

namespace BBT_STR.Patches;

[HarmonyPatch]
internal static class PunchConstructPatch
{
    private static readonly PropertyInfo? Fast = AccessTools.DeclaredProperty(typeof(PunchConstruct), "FastPunchDamage");
    private static readonly PropertyInfo? Strong = AccessTools.DeclaredProperty(typeof(PunchConstruct), "StrongPunchDamage");
    private static readonly MethodInfo?[] Moves = new[] { "ReadyMove", "FastPunchMove", "StrongPunchMove" }
        .Select(name => AccessTools.DeclaredMethod(typeof(PunchConstruct), name, [typeof(IReadOnlyList<Creature>)]))
        .ToArray();
    internal static readonly bool Supported = Moves.All(m => m?.ReturnType == typeof(Task)) &&
        Fast?.PropertyType == typeof(int) && Strong?.PropertyType == typeof(int) &&
        BoxingIntents.Supported && BoxingDamage.Supported;

    internal static bool UsesRing(PunchConstruct enemy) =>
        enemy.CombatState?.Encounter is PunchConstructNormal or PunchOffEventEncounter &&
        DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(enemy) && BoxingStage.Available;

    // Distribute the original threat over more contacts. Keep the ascension
    // increase on fast and heavy punches, and make the opening jabs light.
    internal static int Damage(PunchConstruct enemy, BoxingMove move) => move switch
    {
        BoxingMove.Ready => 2,
        BoxingMove.Fast => Math.Max(1, (int)Fast!.GetValue(enemy)! - 2),
        _ => ((int)Strong!.GetValue(enemy)! + 2) / 3
    };

    private static bool Prepare() => Supported;
    private static IEnumerable<MethodBase> TargetMethods() => Moves.OfType<MethodInfo>();

    private static bool Prefix(PunchConstruct __instance, MethodBase __originalMethod,
        IReadOnlyList<Creature> __0, ref Task __result)
    {
        if (!UsesRing(__instance)) return true;
        var move = __originalMethod.Name switch
        {
            "ReadyMove" => BoxingMove.Ready,
            "FastPunchMove" => BoxingMove.Fast,
            _ => BoxingMove.Heavy
        };
        __result = Run(__instance, move, Damage(__instance, move), __0);
        return false;
    }

    private static async Task Run(PunchConstruct enemy, BoxingMove move, int damage, IReadOnlyList<Creature> targets)
    {
        var combat = enemy.CombatState!;
        using (var leap = new BoxingLeap(enemy))
        {
            await leap.TakeOff();
            if (!DanmakuPhase.IsCurrentCombat(combat) || !enemy.Creature.IsAlive) return;
            await DanmakuPhase.RunAsync(() =>
            {
                if (DanmakuDebugOverride.TryPeekConsumed(out var id, out _) && id == (int)move)
                    DanmakuDebugOverride.TryTakeConsumed(out _, out _);
                return DanmakuPatternResolver.RunBoundAsync(enemy, (int)move, damage);
            }, BoxingStage.Opening(enemy) with { FrameExitProgress = leap.Return });
        }
        if (!DanmakuPhase.IsCurrentCombat(combat) || !enemy.Creature.IsAlive ||
            !combat.Players.Any(p => p.Creature.IsAlive)) return;

        if (move == BoxingMove.Ready)
        {
            SfxCmd.Play("event:/sfx/enemy/enemy_attacks/punch_construct/punch_construct_buff");
            var cast = CreatureCmd.TriggerAnim(enemy.Creature, "Cast", 0.8f / BoxingRound.ActionSpeed);
            if (NCombatRoom.Instance?.GetCreatureNode(enemy.Creature) is { } actor)
            {
                using var track = actor.SpineAnimation.GetCurrentTrack();
                if (track?.GetAnimationName() == "block")
                    track.SetTimeScale(BoxingRound.ActionSpeed);
            }
            await cast;
            if (DanmakuPhase.IsCurrentCombat(combat) && enemy.Creature.IsAlive)
                await CreatureCmd.GainBlock(enemy.Creature, 10m, ValueProp.Move, null);
        }
        else if (move == BoxingMove.Fast)
            await PowerCmd.Apply<FrailPower>(new ThrowingPlayerChoiceContext(), targets.Where(t => t.IsAlive).ToArray(),
                1m, enemy.Creature, null);
    }
}

[HarmonyPatch]
internal static class BoxingIntents
{
    private static readonly MethodInfo? Added =
        AccessTools.DeclaredMethod(typeof(PunchConstruct), nameof(PunchConstruct.AfterAddedToRoom), Type.EmptyTypes);
    private static readonly MethodInfo? SetIntents =
        typeof(MoveState).GetProperty(nameof(MoveState.Intents))?.GetSetMethod(nonPublic: true);
    internal static bool Supported => Added?.ReturnType == typeof(Task) &&
        SetIntents?.GetParameters() is [{ ParameterType: var type }] && type.IsAssignableFrom(typeof(AbstractIntent[]));
    private static bool Prepare() => PunchConstructPatch.Supported;
    private static MethodBase TargetMethod() => Added!;

    // The monster has a bound creature and its own machine here. The asset
    // preload and bestiary also generate moves, but must keep vanilla intents.
    private static void Prefix(PunchConstruct __instance)
    {
        if (!PunchConstructPatch.UsesRing(__instance) || __instance.MoveStateMachine is not { } machine) return;
        foreach (var state in machine.States.Values.OfType<MoveState>())
        {
            BoxingMove? kind = state.Id switch
            {
                "READY_MOVE" => BoxingMove.Ready,
                "FAST_PUNCH_MOVE" => BoxingMove.Fast,
                "STRONG_PUNCH_MOVE" => BoxingMove.Heavy,
                _ => null
            };
            if (kind is not { } move) continue;
            var attack = new MultiAttackIntent(PunchConstructPatch.Damage(__instance, move), BoxingRound.HitCount(move));
            var intents = state.Intents.Where(i => i is not AttackIntent).Prepend(attack).ToArray();
            SetIntents!.Invoke(state, [intents]);
        }
    }
}

[HarmonyPatch]
internal static class BoxingDamage
{
    private static readonly MethodInfo? HookMethod = AccessTools.DeclaredMethod(typeof(Hook), nameof(Hook.ModifyDamage));
    internal static readonly bool Supported = HookMethod?.ReturnType == typeof(decimal) &&
        HookMethod.GetParameters() is [_, _, { ParameterType: var target }, { ParameterType: var dealer },
            _, _, _, _, { ParameterType: var flags }, _, _]
        && target == typeof(Creature) && dealer == typeof(Creature) && flags == typeof(ModifyDamageHookType);
    private static bool Prepare() => Supported;
    private static MethodBase TargetMethod() => HookMethod!;

    // Consume the scope on the first matching damage calculation so triggered
    // relic damage, retaliation, other players and ordinary cards are unaffected.
    private sealed class Strike(Creature attacker, Creature defender)
    {
        internal bool Pending = true;
        internal bool Matches(Creature? target, Creature? dealer) =>
            Pending && ReferenceEquals(dealer, attacker) && ReferenceEquals(target, defender);
    }

    private static readonly AsyncLocal<Strike?> Current = new();
    private static void Prefix(Creature? __2, Creature? __3, ref ModifyDamageHookType __8)
    {
        if (Current.Value is not { } strike || !strike.Matches(__2, __3)) return;
        strike.Pending = false;
        __8 &= ~ModifyDamageHookType.Additive;
    }

    internal static async Task Punch(Creature player, Creature target)
    {
        var previous = Current.Value;
        Current.Value = new Strike(player, target);
        try
        {
            await CreatureCmd.Damage(new ThrowingPlayerChoiceContext(), target, BoxingRound.BaseDamage,
                ValueProp.Move, player, null, null);
        }
        finally { Current.Value = previous; }
    }
}
