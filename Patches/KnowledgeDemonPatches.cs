using System.Reflection;
using System.Runtime.CompilerServices;
using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;

namespace BBT_STR.Patches;

/// <summary>Only the first cycle of the live boss. Subsequent curse sets
/// and attacks run on the original move machine.</summary>
[HarmonyPatch(typeof(KnowledgeDemon))]
internal sealed class KnowledgeOpening(MoveState overload, IReadOnlyList<AbstractIntent> vanillaIntents)
{
    private static readonly ConditionalWeakTable<MonsterMoveStateMachine, KnowledgeOpening> Openings = new();
    private static readonly MethodInfo? SetIntents = typeof(MoveState).GetProperty(nameof(MoveState.Intents))?.GetSetMethod(true);
    private static readonly PropertyInfo? Counter = AccessTools.DeclaredProperty(typeof(KnowledgeDemon), "CurseOfKnowledgeCounter");
    internal static readonly bool Supported = SetIntents != null && Counter is { CanRead: true, CanWrite: true }
        && Counter.PropertyType == typeof(int) && HasMove("CurseOfKnowledgeMove") && HasMove("SlapMove")
        && HasMove("KnowledgeOverwhelmingMove") && HasMove("PonderMove") && AccessTools.DeclaredMethod(typeof(KnowledgeDemon),
            "GenerateMoveStateMachine", Type.EmptyTypes)?.ReturnType == typeof(MonsterMoveStateMachine);

    private static bool HasMove(string name) =>
        AccessTools.DeclaredMethod(typeof(KnowledgeDemon), name, [typeof(IReadOnlyList<Creature>)])?.ReturnType == typeof(Task);
    private static bool Prepare() => Supported;
    internal KnowledgeStage? Current;
    internal List<KnowledgePage> Pages { get; } = [];

    internal static KnowledgeOpening? For(MonsterModel enemy) =>
        enemy is KnowledgeDemon { MoveStateMachine: { } machine, CombatState.Encounter: KnowledgeDemonBoss }
        && Openings.TryGetValue(machine, out var opening) ? opening : null;

    [HarmonyPatch("GenerateMoveStateMachine"), HarmonyPostfix]
    private static void Configure(MonsterMoveStateMachine __result)
    {
        if (__result.States.TryGetValue("KNOWLEDGE_OVERWHELMING_MOVE", out var state)
            && state is MoveState { Intents: [MultiAttackIntent] } move)
            Openings.Add(__result, new KnowledgeOpening(move, move.Intents));
    }

    [HarmonyPatch("CurseOfKnowledgeMove"), HarmonyPrefix]
    private static bool Receive(KnowledgeDemon __instance, IReadOnlyList<Creature> __0, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance) || For(__instance) is not { } opening ||
            Counter!.GetValue(__instance) is not 0) return true;
        __result = opening.Choose(__instance, __0);
        return false;
    }

    private async Task Choose(KnowledgeDemon enemy, IReadOnlyList<Creature> targets)
    {
        var combat = enemy.CombatState!;
        SetIntents!.Invoke(overload, [new AbstractIntent[] { new SingleAttackIntent(OverloadDamage) }]);
        foreach (var target in targets)
        {
            if (target.IsDead || target.Player is not { } player) continue;
            var left = combat.CreateCard(ModelDb.Card<Disintegration>(), player);
            left.DynamicVars["DisintegrationPower"].BaseValue = 6;
            Pages.Add(new KnowledgePage(player, left, combat.CreateCard(ModelDb.Card<MindRot>(), player)));
        }
        await Run(enemy, KnowledgeStage.GiftId, 0);
        foreach (var page in Pages)
        {
            if (!DanmakuPhase.IsCurrentCombat(combat) || enemy.Creature.IsDead) return;
            if (page.Owner.Creature.IsAlive && page.Chosen is KnowledgeDemon.IChoosable gift) await gift.OnChosen();
        }
        if (DanmakuPhase.IsCurrentCombat(combat) && enemy.Creature.IsAlive)
            Counter!.SetValue(enemy, 1);
    }

    [HarmonyPatch("SlapMove"), HarmonyPrefix]
    private static bool Lash(KnowledgeDemon __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance) || For(__instance) is not { } opening
            || Counter!.GetValue(__instance) is not 1) return true;
        __result = opening.Run(__instance, KnowledgeStage.WhipId,
            AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 18, 17));
        return false;
    }

    [HarmonyPatch("KnowledgeOverwhelmingMove"), HarmonyPrefix]
    private static bool Read(KnowledgeDemon __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance) || For(__instance) is not { } opening
            || Counter!.GetValue(__instance) is not 1) return true;
        __result = opening.Last(__instance);
        return false;
    }

    private static int OverloadDamage => AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies,
        KnowledgeRules.DeadlyOverload, KnowledgeRules.Overload);

    private async Task Last(KnowledgeDemon enemy)
    {
        var machine = enemy.MoveStateMachine!;
        try { await Run(enemy, KnowledgeStage.OverloadId, OverloadDamage); }
        finally
        {
            SetIntents!.Invoke(overload, [vanillaIntents]);
            if (!enemy.IsBurnt) Openings.Remove(machine);
        }
    }

    [HarmonyPatch("PonderMove"), HarmonyPrefix]
    private static bool Mend(KnowledgeDemon __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance) || For(__instance) is not { } opening ||
            !__instance.IsBurnt || Counter!.GetValue(__instance) is not 1) return true;
        __result = opening.Reflect(__instance);
        return false;
    }

    private async Task Reflect(KnowledgeDemon enemy)
    {
        var machine = enemy.MoveStateMachine!;
        var combat = enemy.CombatState!;
        try
        {
            await Run(enemy, KnowledgeStage.PonderId, AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 13, 11));
            if (!DanmakuPhase.IsCurrentCombat(combat) || enemy.Creature.IsDead) return;
            enemy.IsBurnt = false;
            await PowerCmd.Apply<StrengthPower>(new ThrowingPlayerChoiceContext(), enemy.Creature,
                AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 3, 2), enemy.Creature, null);
        }
        finally { Openings.Remove(machine); }
    }

    private async Task Run(KnowledgeDemon enemy, int id, int damage)
    {
        using var stage = new KnowledgeStage(this, enemy, id, damage);
        Current = stage;
        try
        {
            await DanmakuPhase.RunAsync(() => DanmakuPatternResolver.RunBoundAsync(enemy, id, damage),
                (id switch
                {
                    KnowledgeStage.GiftId => DanmakuArenaOpenConfig.Custom(KnowledgeRules.GiftFrame),
                    KnowledgeStage.PonderId => DanmakuArenaOpenConfig.Custom(KnowledgeStage.PonderFrame) with { SoulInTransition = true },
                    _ => DanmakuArenaOpenConfig.Default
                }) with
                {
                    SoulColor = DanmakuSoulColor.Red,
                    Unfold = stage.Open,
                    Fold = stage.Close,
                    WaitingForPlayers = () => stage.WaitingOrPaused
                });
        }
        finally { Current = null; }
    }
}
