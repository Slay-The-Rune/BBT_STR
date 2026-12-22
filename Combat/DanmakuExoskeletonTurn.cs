using System.Runtime.CompilerServices;
using BBT_STR.Combat.Patterns;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Models.Monsters;

namespace BBT_STR.Combat;

internal static class DanmakuExoskeletonTurn
{
    internal const string SkitterMove = "SKITTER_MOVE";
    private const string MandiblesMove = "MANDIBLES_MOVE";
    private static readonly ConditionalWeakTable<ICombatState, EncounterState> Encounters = new();

    internal static bool IsEncounter(ICombatState? combat) => combat?.Encounter is ExoskeletonsWeak or ExoskeletonsNormal;

    internal static int SkitterDamage => AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 16, 14);
    private static int MandiblesDamage => AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 9, 8);

    internal static void Snapshot(ICombatState combat)
    {
        if (IsEncounter(combat))
        {
            var state = Encounters.GetOrCreateValue(combat);
            if (state.Turn?.Round != combat.RoundNumber)
                state.Turn = new Turn(combat.RoundNumber, state.Difficulty);
        }
    }

    internal static async Task RecordEnrageAsync(ICombatState combat, Task enrage)
    {
        await enrage;
        Encounters.GetOrCreateValue(combat).Difficulty = 1;
    }

    internal static Task RunAsync(Exoskeleton monster, int pattern)
    {
        var combat = monster.CombatState;
        var state = Encounters.GetOrCreateValue(combat);
        if (state.Turn is not { } turn || turn.Round != combat.RoundNumber)
        {
            // A direct move call outside the native turn loop has no parallel group.
            return RunGroupAsync(combat, state, state.Difficulty, [monster], [CreateAttack(monster, pattern)]);
        }

        return turn.AttackTask ??= RunTurnAsync(combat, state, turn.Difficulty);
    }

    private static Task RunTurnAsync(ICombatState combat, EncounterState state, int difficulty)
    {
        // Every living body takes a part, even when its vanilla intent is Enrage.
        var living = combat.Enemies.Where(c => c.IsAlive && c.Monster is Exoskeleton)
            .OrderBy(c => SlotOrder(c.SlotName)).ThenBy(c => c.CombatId)
            .Select(c => c.Monster!).ToArray();
        var attacks = living.Where(m => m is { SpawnedThisTurn: false, NextMove.Id: SkitterMove or MandiblesMove })
            .Select(m => CreateAttack(m, m.NextMove.Id == SkitterMove
                ? DanmakuExoskeletonScore.SkitterId : DanmakuExoskeletonScore.MandiblesId)).ToArray();
        return attacks.Length == 0 ? Task.CompletedTask : RunGroupAsync(combat, state, difficulty, living, attacks);
    }

    private static int SlotOrder(string? slot) => slot switch
    {
        "first" => 0, "second" => 1, "third" => 2, "fourth" => 3, _ => 4,
    };

    private static DanmakuExoskeletonPattern.Attack CreateAttack(MonsterModel monster, int pattern) =>
        new(monster, pattern, pattern == DanmakuExoskeletonScore.SkitterId ? SkitterDamage : MandiblesDamage);

    private static Task RunGroupAsync(ICombatState combat, EncounterState state, int difficulty, MonsterModel[] actors,
        DanmakuExoskeletonPattern.Attack[] attacks)
    {
        var debug = DanmakuDebugOverride.TryPeekPending(out _, out _);
        var opening = debug ? DanmakuArenaOpenConfig.Default : DanmakuExoskeletonPattern.Opening;
        return DanmakuPhase.RunAsync(() =>
        {
            if (DanmakuDebugOverride.TryTakeConsumed(out var overrideId, out var overrideDifficulty))
            {
                var lead = attacks[0];
                return DanmakuPatternResolver.ResolveRunner(overrideId, overrideDifficulty)(lead.Monster, lead.Damage);
            }

            // This callback runs once for the group. A buff-only turn never gets here.
            var seed = DanmakuExoskeletonPattern.Seed(combat);
            var score = state.Sequence.Next(difficulty, actors.Length, attacks.Length, seed);
            return DanmakuExoskeletonPattern.PlayAsync(score, difficulty, attacks, actors);
        }, opening);
    }

    private sealed class EncounterState
    {
        internal readonly DanmakuExoskeletonScore.Sequence Sequence = new();
        internal int Difficulty;
        internal Turn? Turn;
    }

    private sealed record Turn(int Round, int Difficulty)
    {
        internal Task? AttackTask;
    }
}
