using System.Reflection;
using BBT_STR.Combat;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;

public static partial class LiveCombatProbe
{
    // Only the isolated probe supplies moving targets. No shipped encounter
    // or console pattern is needed to exercise the actual SOUL controllers.
    private static void InstallCyanDummy()
    {
        var dummy = _mod.GetType("BBT_STR.Monsters.TestDanmakuEnemy", true)!;
        new Harmony("BBT_STR.Live.CyanDummy").Patch(AccessTools.Method(dummy, "GenerateMoveStateMachine"),
            prefix: new HarmonyMethod(typeof(LiveCombatProbe), nameof(CyanDummyMoves)));
    }

    private static bool CyanDummyMoves(MonsterModel __instance, ref MonsterMoveStateMachine __result)
    {
        var lesson = new MoveState("ATTACK_8", _ => CyanTrial(__instance, 4), new SingleAttackIntent(2));
        var fork = new MoveState("ATTACK_6_DEFEND", _ => CyanTrial(__instance, 13), new SingleAttackIntent(2));
        var rest = new MoveState("BUFF_MALICE", _ => Task.CompletedTask, new UnknownIntent());
        var rings = new MoveState("ACT_INTENT", _ => CyanTrial(__instance, 21), new SingleAttackIntent(2));
        lesson.FollowUpState = fork;
        fork.FollowUpState = rest;
        rest.FollowUpState = rings;
        rings.FollowUpState = lesson;
        __result = new MonsterMoveStateMachine([lesson, fork, rest, rings], lesson);
        return false;
    }

    private static Task CyanTrial(MonsterModel dummy, int count)
    {
        var config = Activator.CreateInstance(ModType("DanmakuArenaOpenConfig"), true)!;
        config.GetType().GetProperty("SoulColor", Instance)!.SetValue(config, Enum.Parse(ModType("DanmakuSoulColor"), "Cyan"));
        var arrivals = CombatManager.Instance!.DebugOnlyGetState()!.Players.ToDictionary(
            p => p.NetId, _ => CyanPracticeLayout.Arrival - Vector2.One * 168);
        config.GetType().GetProperty("SoulArrivals", Instance)!.SetValue(config, arrivals);
        Func<Task> body = () => RunCyanTrial(dummy, count);
        return (Task)ModType("DanmakuPhase").GetMethod("RunAsync", Static)!.Invoke(null, [body, config])!;
    }

    private static async Task RunCyanTrial(MonsterModel dummy, int count)
    {
        var field = GetBulletField()!;
        var arena = _arena.GetValue(null)!;
        var type = field.GetType();
        var targets = type.GetProperty("PracticeTargets", Instance)!;
        var prompt = count == 4 ? new Node2D { Name = "CyanLesson", ZIndex = 10 } : null;
        if (prompt != null) ((Control)ReadKin(field, "Node")).AddChild(prompt);
        var hint = Activator.CreateInstance(ModType("CyanHint"), true)!;
        var tick = hint.GetType().GetMethod("TickStop", Instance)!;
        var sample = type.GetMethod("SamplePracticeTargets", Instance)!;
        var next = ModType("DanmakuFrameWait").GetMethod("NextClampedDeltaAsync", Static)!;
        Func<int, float, Vector2> position = count == 21 ? CyanFixture.Rings : CyanFixture.Fork;
        var board = Activator.CreateInstance(ModType("CyanTargets"), Instance | BindingFlags.Public,
            null, [position, prompt], null)!;
        type.GetMethod("BeginSimulation", Instance)!.Invoke(field, [dummy, ReadKin(arena, "LocalSoul")]);
        try
        {
            targets.SetValue(field, board);
            var make = board.GetType().GetMethod("CreatePearl", Static)!;
            var spawn = type.GetMethod("SpawnAt", Instance)!;
            var shared = new HashSet<ulong>();
            for (var i = 0; i < count; i++)
            {
                var bullet = make.Invoke(null, [position(i, 0)])!;
                bullet.GetType().GetProperty("Damage", Instance)!.SetValue(bullet, 2);
                bullet.GetType().GetProperty("SharedHitPlayers", Instance)!.SetValue(bullet, shared);
                spawn.Invoke(field, [bullet, dummy, "probe.cyan", (uint)i]);
            }
            ModType("DanmakuTimeStopController").GetMethod("OnPracticeTargetsReady", Static)!.Invoke(null, [arena]);
            while (PearlTime < 110 || Cuts is { } remaining && ReadKin(remaining, "Finishing") is true)
            {
                var dt = await (Task<float>)next.Invoke(null,null)!;
                sample.Invoke(field, [PearlTime + dt * 30, false]);
                if (prompt != null && (int)Cyan("Charges")! == 1)
                    tick.Invoke(hint, [prompt, new Vector2(336,336), dt]);
            }
        }
        finally
        {
            if (prompt != null && GodotObject.IsInstanceValid(prompt)) prompt.QueueFree();
            if (ReferenceEquals(targets.GetValue(field),board))
            {
                targets.SetValue(field, null);
                type.GetMethod("RemoveByTypeId", Instance)!.Invoke(field, ["cyan_practice_pearl"]);
                type.GetMethod("EndSimulation", Instance)!.Invoke(field, null);
            }
        }
    }
}
