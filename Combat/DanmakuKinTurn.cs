using System.Runtime.CompilerServices;
using BBT_STR.Combat.Patterns;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;

namespace BBT_STR.Combat;

/// <summary>One plan per actual enemy turn. Each native TakeTurn still advances its own move machine.</summary>
internal static class DanmakuKinTurn
{
    private static readonly ConditionalWeakTable<ICombatState, KinMemory> Encounters = new();

    internal static bool Applies(MonsterModel monster) => monster.CombatState?.Encounter is TheKinBoss
        && DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(monster);

    internal static void Snapshot(ICombatState combat)
    {
        if (combat.Encounter is not TheKinBoss) return;
        var memory = Encounters.GetOrCreateValue(combat);
        var cast = new KinCast();
        var sources = new Dictionary<KinRole, KinSource>();
        foreach (var enemy in combat.Enemies)
        {
            if (!enemy.IsAlive || enemy.Monster is not (KinFollower or KinPriest)) continue;
            var monster = enemy.Monster;
            var role = RoleOf(monster);
            var move = monster.SpawnedThisTurn ? KinMove.None : MoveOf(monster);
            cast = role switch
            {
                KinRole.A => cast with { A = move }, KinRole.B => cast with { B = move },
                KinRole.C => cast with { C = move }, _ => cast with { Priest = move }
            };
            sources[role] = new KinSource(monster, Damage(monster));
        }
        var seed = combat.RunState.Rng.Seed;
        var roll = unchecked((int)(seed ^ (seed >> 32) ^ (uint)combat.RunState.TotalFloor * 7919u
            ^ (uint)combat.RoundNumber * 104729u));
        var score = KinScore.Create(cast, Math.Min(1, DanmakuStrengthenCounter.Count), memory.Red,
            !memory.Painted, roll);
        memory.Turn = new Turn(combat.RoundNumber, score, sources);
        memory.Observe(sources);
    }

    internal static KinMemory? MemoryOf(MonsterModel monster) =>
        Encounters.TryGetValue(monster.CombatState, out var memory) ? memory : null;

    internal static KinRole RoleOf(MonsterModel monster) => monster switch
    {
        KinFollower { Index: 0 } => KinRole.A,
        KinFollower { Index: 1 } => KinRole.B,
        KinFollower => KinRole.C,
        _ => KinRole.Priest,
    };

    private static KinMove MoveOf(MonsterModel monster) => monster.NextMove?.Id switch
    {
        "QUICK_SLASH_MOVE" => KinMove.Slash,
        "BOOMERANG_MOVE" => KinMove.Throw,
        "POWER_DANCE_MOVE" => KinMove.Dance,
        "ORB_OF_FRAILTY_MOVE" => KinMove.Frail,
        "ORB_OF_WEAKNESS_MOVE" => KinMove.Weak,
        "BEAM_MOVE" => KinMove.Beam,
        "RITUAL_MOVE" => KinMove.Ritual,
        _ => KinMove.None,
    };

    // GetSingleDamage already includes modifiers. ResolveContactAsync applies them at impact.
    private static int Damage(MonsterModel monster) =>
        (int)(monster.NextMove?.Intents.OfType<AttackIntent>().FirstOrDefault()?.DamageCalc?.Invoke() ?? 0);

    internal static Task Attack(MonsterModel monster, KinMove move)
    {
        var combat = monster.CombatState;
        var memory = Encounters.GetOrCreateValue(combat);
        var role = RoleOf(monster);
        if (memory.Turn is { } turn && turn.Round == combat.RoundNumber && turn.Score.Cast[role] == move)
            return turn.Playing ??= Run(turn, memory, monster);

        // A forced move (outside the turn loop) must never borrow the attacks of bystanders.
        var solo = KinCast.Preview((int)move);
        var score = KinScore.Create(solo, Math.Min(1, DanmakuStrengthenCounter.Count), memory.Red, !memory.Painted, 0);
        var slot = KinScore.Roles.Single(r => solo[r] == move);
        return Run(new Turn(combat.RoundNumber, score, new() { [slot] = new(monster, Damage(monster)) }), memory, monster);
    }

    private static Task Run(Turn turn, KinMemory memory, MonsterModel lead)
    {
        var debug = DanmakuDebugOverride.TryPeekPending(out _, out _);
        var opening = debug ? DanmakuArenaOpenConfig.Default : Opening(turn.Score.Paint, turn.Score.RedIn);
        if (!debug && turn.Score.RedIn)
            opening = opening with { SoulArrivals = memory.RedLandings };
        return DanmakuPhase.RunAsync(() =>
        {
            if (DanmakuDebugOverride.TryTakeConsumed(out var id, out var difficulty))
                return DanmakuPatternResolver.ResolveRunner(id, difficulty)(lead, Damage(lead));

            return DanmakuKinPattern.PlayAsync(turn.Score, memory, turn.Sources);
        }, opening);
    }

    internal static DanmakuArenaOpenConfig PreviewOpening(int id) => Opening(id == 81, id is 83 or 91);

    private static DanmakuArenaOpenConfig Opening(bool paint, bool red)
    {
        var frame = DanmakuArena.FrameBorderWidth * 2f;
        // FinishAppearInInterior clamps the whole heart sprite before the script owns it.
        var size = paint ? Vector2.One * KinMotion.OpenSize
            : red ? new Vector2(384f + frame, 288f + frame) : Vector2.One * DanmakuArena.ArenaSize;
        return DanmakuArenaOpenConfig.Custom(size) with
        {
            SoulColor = red || paint ? DanmakuSoulColor.Red : DanmakuSoulColor.Green,
            SquareShield = true,
        };
    }

    internal static void RegisterPreviews()
    {
        foreach (var id in Enumerable.Range(65, 5).Concat(Enumerable.Range(81, 12)))
        {
            foreach (var difficulty in new[] { 0, 1 })
                DanmakuPatternRegistry.Register(id, difficulty,
                    (enemy, damage) => Preview(enemy, damage, id, difficulty));
        }
    }

    private static Task Preview(MonsterModel lead, int damage, int id, int difficulty)
    {
        var cast = KinCast.Preview(id);
        var score = KinScore.Create(cast, difficulty, id is 83 or 91, id == 81, 0);
        var sources = new Dictionary<KinRole, KinSource>();
        foreach (var role in KinScore.Roles.Where(r => cast[r] != KinMove.None))
        {
            var model = lead.CombatState.Enemies.FirstOrDefault(e => e.IsAlive
                && e.Monster is KinFollower or KinPriest && RoleOf(e.Monster) == role)?.Monster;
            sources[role] = new(model ?? lead, damage, StandIn: model == null);
        }
        return DanmakuKinPattern.PlayAsync(score, new KinMemory(), sources);
    }

    internal sealed record Turn(int Round, KinScore Score, Dictionary<KinRole, KinSource> Sources)
    {
        internal Task? Playing;
    }
}

internal sealed record KinSource(MonsterModel Monster, int Damage, bool StandIn = false);

internal sealed class KinMemory
{
    internal DanmakuKinTurn.Turn? Turn;
    internal KinStage? Stage;
    internal bool Painted, Red, Answered;
    internal readonly Dictionary<ulong, Vector2> RedLandings = [];
    internal KinRole? Offer;
    private int _followers = 2;

    internal void Observe(Dictionary<KinRole, KinSource> cast)
    {
        var followers = cast.Keys.Where(role => role != KinRole.Priest).ToArray();
        if (_followers > 1 && followers.Length == 1) Offer = followers[0];
        if (followers.Length == 0) Offer = null;
        _followers = followers.Length;
    }
}
