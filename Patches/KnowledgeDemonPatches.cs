using System.Reflection;
using System.Runtime.CompilerServices;
using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.Nodes.Audio;

namespace BBT_STR.Patches;

/// <summary>The opening belongs to one move machine, never a global turn number.
/// Leave the original curse move in charge of speech, its counter and branching.</summary>
[HarmonyPatch(typeof(KnowledgeDemon))]
internal sealed class KnowledgeOpening(MoveState overload, IReadOnlyList<AbstractIntent> vanillaIntents)
{
    private static readonly ConditionalWeakTable<MonsterMoveStateMachine, KnowledgeOpening> Openings = new();
    private static readonly MethodInfo? SetIntents =
        typeof(MoveState).GetProperty(nameof(MoveState.Intents))?.GetSetMethod(true);
    internal static readonly bool Supported = SetIntents != null &&
        HasMove("ChooseCurse", typeof(Creature)) && HasMove("SlapMove", typeof(IReadOnlyList<Creature>)) &&
        HasMove("KnowledgeOverwhelmingMove", typeof(IReadOnlyList<Creature>)) &&
        HasMove("PonderMove", typeof(IReadOnlyList<Creature>)) &&
        AccessTools.DeclaredMethod(typeof(KnowledgeDemon), "GenerateMoveStateMachine", Type.EmptyTypes)
            ?.ReturnType == typeof(MonsterMoveStateMachine);

    private static bool HasMove(string name, Type argument) =>
        AccessTools.DeclaredMethod(typeof(KnowledgeDemon), name, [argument])?.ReturnType == typeof(Task);

    private static bool Prepare() => Supported;
    internal readonly KnowledgeMemory Memory = new();
    private Task? _gifts;

    private static int Hard(int normal, int deadly) =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, deadly, normal);

    internal static KnowledgeOpening? For(MonsterModel enemy) =>
        enemy is KnowledgeDemon { MoveStateMachine: { } machine, CombatState.Encounter: KnowledgeDemonBoss }
            && Openings.TryGetValue(machine, out var cycle) ? cycle : null;

    [HarmonyPatch("GenerateMoveStateMachine"), HarmonyPostfix]
    private static void Configure(MonsterMoveStateMachine __result)
    {
        // Also invoked for intent preloading before the monster owns a Creature.
        if (SetIntents == null ||
            !__result.States.TryGetValue("KNOWLEDGE_OVERWHELMING_MOVE", out var state) ||
            state is not MoveState move || move.Intents is not [MultiAttackIntent]) return;
        Openings.Add(__result, new KnowledgeOpening(move, move.Intents));
    }

    [HarmonyPatch("ChooseCurse"), HarmonyPrefix]
    private static bool Receive(KnowledgeDemon __instance, Creature __0, ref Task __result)
    {
        if (__0.IsDead || !DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance)
            || For(__instance) is not { } cycle) return true;
        // The game awaits every player's choice concurrently. They share a single
        // arena, including the case where a late reader needs the standard picker.
        __result = cycle._gifts ??= cycle.ChooseAsync(__instance);
        return false;
    }

    private async Task ChooseAsync(KnowledgeDemon enemy)
    {
        var combat = enemy.CombatState!;
        Memory.Power = Hard(18, 24);
        SetIntents!.Invoke(overload, [new AbstractIntent[] { new SingleAttackIntent(Memory.Power) }]);
        foreach (var player in combat.Players.Where(p => p.Creature.IsAlive))
        {
            var left = combat.CreateCard(ModelDb.Card<Disintegration>(), player);
            left.DynamicVars["DisintegrationPower"].BaseValue = 6;
            Memory.Pages.Add(new KnowledgePage(player, left, combat.CreateCard(ModelDb.Card<MindRot>(), player)));
        }
        await DanmakuPhase.RunAsync(() => DanmakuPatternResolver.RunForMoveAsync(enemy,
            KnowledgeStage.GiftId, 0), DanmakuArenaOpenConfig.Custom(new Vector2(702, 414), layoutOffset: new Vector2(0, 83)));
        if (!DanmakuPhase.IsCurrentCombat(combat) || enemy.Creature.IsDead) return;

        var resume = false;
        foreach (var page in Memory.Pages)
        {
            if (page.Index != null || page.Owner.Creature.IsDead || !KnowledgeExchange.Connected(page.Owner)) continue;
            var picked = await CardSelectCmd.FromChooseACardScreen(new BlockingPlayerChoiceContext(),
                [page.Left, page.Right], page.Owner);
            if (!DanmakuPhase.IsCurrentCombat(combat) || enemy.Creature.IsDead) return;
            if (picked == null) continue;
            page.Index = picked == page.Left ? 0 : 1;
            resume = true;
        }
        if (resume && DanmakuPhase.IsCurrentCombat(combat))
        {
            Memory.Resuming = true;
            await DanmakuPhase.RunAsync(() => DanmakuPatternResolver.RunBoundAsync(enemy,
                KnowledgeStage.GiftId, 0), DanmakuArenaOpenConfig.Custom(new Vector2(702, 414), layoutOffset: new Vector2(0, 83)));
        }

        foreach (var page in Memory.Pages)
        {
            if (!DanmakuPhase.IsCurrentCombat(combat) || enemy.Creature.IsDead) break;
            if (page.Owner.Creature.IsAlive && page.Card is KnowledgeDemon.IChoosable choice)
                await choice.OnChosen();
        }
    }

    [HarmonyPatch("SlapMove"), HarmonyPrefix]
    private static bool Slap(KnowledgeDemon __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance) || For(__instance) == null)
            return true;
        __result = DanmakuPhase.RunAsync(() => DanmakuPatternResolver.RunForMoveAsync(__instance,
            KnowledgeStage.WhipId, Hard(17, 18)), DanmakuArenaOpenConfig.Custom(new Vector2(532, 392)));
        return false;
    }

    [HarmonyPatch("KnowledgeOverwhelmingMove"), HarmonyPrefix]
    private static bool Read(KnowledgeDemon __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance) || For(__instance) is not { } cycle
            || cycle.Memory.Power <= 0)
            return true;
        __result = DanmakuPhase.RunAsync(() => DanmakuPatternResolver.RunForMoveAsync(__instance,
            KnowledgeStage.OverloadId, cycle.Memory.Power));
        return false;
    }

    [HarmonyPatch("PonderMove"), HarmonyPrefix]
    private static bool Ponder(KnowledgeDemon __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance) || For(__instance) is not { } cycle)
            return true;
        __result = cycle.PonderAsync(__instance);
        return false;
    }

    private async Task PonderAsync(KnowledgeDemon enemy)
    {
        var machine = enemy.MoveStateMachine!;
        var combat = enemy.CombatState!;
        try
        {
            await CreatureCmd.TriggerAnim(enemy.Creature, "HealTrigger", 1.8f);
            if (!DanmakuPhase.IsCurrentCombat(combat) || enemy.Creature.IsDead) return;
            NRunMusicController.Instance?.UpdateMusicParameter("knowledge_demon_progress", 2f);
            enemy.IsBurnt = false;
            await DanmakuPhase.RunAsync(() => DanmakuPatternResolver.RunForMoveAsync(enemy,
                KnowledgeStage.PonderId, Hard(11, 13)), DanmakuArenaOpenConfig.Custom(new Vector2(500, 372), layoutOffset: new Vector2(0, 99)));
            if (!DanmakuPhase.IsCurrentCombat(combat) || enemy.Creature.IsDead) return;
            await CreatureCmd.Heal(enemy.Creature, 30 * combat.Players.Count);
            if (DanmakuPhase.IsCurrentCombat(combat) && enemy.Creature.IsAlive)
                await PowerCmd.Apply<StrengthPower>(new ThrowingPlayerChoiceContext(), enemy.Creature,
                    Hard(2, 3), enemy.Creature, null);
        }
        finally
        {
            SetIntents!.Invoke(overload, [vanillaIntents]);
            Openings.Remove(machine);
        }
    }
}
