using System.Reflection;
using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Rooms;

internal static class PatternScenarios
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(5);
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static T Read<T>(object run, string name) => (T)run.GetType().GetField(name, Private)!.GetValue(run)!;
    private static object NewRun(Type pattern, string name, params object[] args) =>
        Activator.CreateInstance(pattern.GetNestedType(name, BindingFlags.NonPublic)!, Private, null, args, null)!;
    private static Task Run(object run) => (Task)run.GetType().GetMethod("RunAsync", Private)!.Invoke(run, null)!;

    internal static async Task RunAsync(CombatManager manager, Action<bool, string> check)
    {
        var watchdog = new TaskCompletionSource<float>();
        DanmakuFrameWait.NextFrame = () => watchdog.Task;
        NCombatRoom.Instance = new();
        try
        {
            await TutorialsAsync(manager, check, joinerFirst: false);
            await TutorialsAsync(manager, check, joinerFirst: true);
            await MawlerAsync(manager, check);
            await CryCurrentCleanupAsync(manager, check);
            await CryCleanupAsync(manager, check, successorPhase: true);
            await CryCleanupAsync(manager, check, successorPhase: false);
        }
        finally
        {
            DanmakuFrameWait.PatternFrame = null;
            DanmakuDeathPresentationGate.Wait = null;
            DanmakuPhase.CancelCurrentCombat();
            watchdog.TrySetResult(.05f);
            NCombatRoom.Instance = null;
        }
    }

    // Two complete production PlowRun state machines, with real sessions and phase authority.
    // Reflection only constructs/observes the private runner; no transition logic is copied here.
    private static async Task TutorialsAsync(CombatManager manager, Action<bool, string> check, bool joinerFirst)
    {
        manager.StartCombat(new State());
        var arena = DanmakuArenaHost.Scene;
        var soul = arena.LocalSoul;
        soul.ScriptedMotion = false;
        var ownerFrames = new Frames();
        var joinerFrames = new Frames();
        DanmakuFrameWait.PatternFrame = () => (DanmakuPhase.CanChangeLayout ? ownerFrames : joinerFrames).Next();
        object? owner = null, joiner = null;
        bool joinerAuthority = true;
        async Task Tutorial(bool opens)
        {
            var enemy = new MonsterModel();
            using var session = new DanmakuCeremonialBeastPlowSession(arena, soul, enemy, new());
            var run = NewRun(typeof(DanmakuCeremonialBeastPlowPattern), "PlowRun", session, enemy, new Creature(), 12, true);
            if (opens) owner = run;
            else { joiner = run; joinerAuthority = DanmakuPhase.CanChangeLayout; }
            await Run(run);
        }
        var first = DanmakuPhase.RunAsync(() => Tutorial(true), DanmakuCeremonialBeastPlowPattern.OpeningConfig());
        var second = DanmakuPhase.RunAsync(() => Tutorial(false), DanmakuArenaOpenConfig.Custom(new(700, 100)));
        check(owner != null && joiner != null && !Read<bool>(owner!, "_control") && !Read<bool>(joiner!, "_control")
            && !DanmakuOrangeSoulGameplay.IsActive && !joinerAuthority && !Read<bool>(joiner!, "_ownsScriptedMotion"),
            "both real tutorials enter red before orange; joiner never owns layout or scripted soul motion");

        if (joinerFirst)
        {
            for (var i = 0; i < 90; i++) joinerFrames.Step();
            check(!Read<bool>(joiner!, "_control") && !DanmakuOrangeSoulGameplay.IsActive,
                "early joiner transformation safely waits for the opener to supply orange");
        }
        for (var i = 0; i < 240 && !Task.WhenAll(first, second).IsCompleted; i++)
        {
            ownerFrames.Step();
            joinerFrames.Step();
            await Task.Yield();
        }
        check(first.IsCompleted && second.IsCompleted,
            "both real tutorial state machines complete within twelve simulated seconds");
        await Task.WhenAll(first, second).WaitAsync(Deadline);
        check(Read<bool>(owner!, "_control") && Read<bool>(joiner!, "_control")
            && !Read<bool>(joiner!, "_ownsScriptedMotion") && !soul.ScriptedMotion,
            "both production tutorials release local control and scripted motion after shared orange");
        check(Read<float>(owner!, "_runTime") < 14 && Read<float>(joiner!, "_runTime") < 14
            && Read<object>(joiner!, "_stage").ToString() == "Done"
            && Read<float>(joiner!, "_clock") == 1 && DanmakuOrangeSoulGameplay.WorldTimeScale == 1,
            "joiner completes the actual timeline before timeout and stops applying its old slow clock");
        check(Read<object?>(joiner!, "_transform") == null && Read<object?>(joiner!, "_slow") == null
            && Read<float>(joiner!, "_expandTime") < 0 && Read<float>(joiner!, "_gapTime") < 0,
            "joiner disposes transformation/slowmo without resizing or opening the selected frame");
    }

    private static async Task MawlerAsync(CombatManager manager, Action<bool, string> check)
    {
        foreach (var orange in new[] { false, true })
        {
            manager.StartCombat(new State());
            var hold = new TaskCompletionSource();
            var selected = orange ? DanmakuArenaOpenSetup.Orange()
                : DanmakuArenaOpenConfig.Custom(new(800, 500), layoutOffset: new(28, -40));
            var opener = DanmakuPhase.RunAsync(() => hold.Task, selected);
            var arena = DanmakuArenaHost.Scene;
            var otherSoul = new DanmakuSoul();
            arena.Souls.Add(otherSoul);
            arena.LocalSoul.Node.Position = new(75, 32);
            otherSoul.Node.Position = new(133, 97);
            var size = arena.OuterSize;
            var offset = arena.Offset;
            var bounds = arena.BulletField.Bounds;
            var centers = otherSoul.Centers;
            var gate = new TaskCompletionSource();
            DanmakuDeathPresentationGate.Wait = () => gate.Task;
            var enemy = new MonsterModel();
            var strike = DanmakuPhase.RunAsync(() => DanmakuMawlerStrikeOps.RunClawAsync(enemy, 12),
                DanmakuArenaOpenConfig.Custom(DanmakuMawlerCorridor.ComputeOuterSize(), allowThinHeight: true));
            check(arena.BulletField.Leases == 1 && arena.OuterSize == size && arena.Offset == offset
                && arena.BulletField.Bounds == bounds && arena.LocalSoul.Node.Position == new Vector2(75, 32)
                && otherSoul.Node.Position == new Vector2(133, 97) && otherSoul.Centers == centers,
                "production Mawler initialization preserves the selected " + (orange ? "orange" : "custom") + " layout, souls and field bounds");
            enemy.Creature.IsDead = true;
            gate.SetResult();
            await strike.WaitAsync(Deadline);
            DanmakuDeathPresentationGate.Wait = null;
            hold.SetResult();
            await opener.WaitAsync(Deadline);
            arena.Souls.Remove(otherSoul);
        }
        manager.StartCombat(new State());
        var wait = new TaskCompletionSource();
        DanmakuDeathPresentationGate.Wait = () => wait.Task;
        var soloEnemy = new MonsterModel();
        var solo = DanmakuPhase.RunAsync(() => DanmakuMawlerStrikeOps.RunRipAsync(soloEnemy, 12),
            DanmakuArenaOpenConfig.Custom(DanmakuMawlerCorridor.ComputeOuterSize(), allowThinHeight: true));
        check(DanmakuArenaHost.Scene.OuterSize == DanmakuMawlerCorridor.ComputeOuterSize() && DanmakuArenaHost.Scene.Thin
            && DanmakuMawlerCorridor.GetColumnRect(DanmakuArenaHost.Scene.BulletCoordinateBounds, 6).End.X
                == DanmakuArenaHost.Scene.BulletCoordinateBounds.End.X,
            "standalone production Mawler retains its original thin seven-column corridor through phase config");
        soloEnemy.Creature.IsDead = true;
        wait.SetResult();
        await solo.WaitAsync(Deadline);
        DanmakuDeathPresentationGate.Wait = null;
    }

    private static async Task CryCurrentCleanupAsync(CombatManager manager, Action<bool, string> check)
    {
        manager.StartCombat(new State());
        var arena = DanmakuArenaHost.Scene;
        var soul = arena.LocalSoul;
        var room = new Control();
        room.AddChildSafely(arena.Node);
        arena.Node.AddChildSafely(arena.Interior);
        soul.ReparentTo(arena.Interior);
        arena.Node.ZIndex = 9;
        arena.Node.ZAsRelative = true;
        arena.Node.Visible = true;
        soul.Node.ZIndex = 3;
        soul.Node.ZAsRelative = true;
        var frames = new Frames();
        DanmakuFrameWait.PatternFrame = frames.Next;
        DanmakuOrangeSoulGameplay.FakeCamXDr = 0;
        var enemy = new MonsterModel();
        var move = DanmakuPhase.RunAsync(() => DanmakuCeremonialBeastCryPattern.RunDifficulty0Async(enemy, 12),
            DanmakuArenaOpenSetup.Orange());
        DanmakuOrangeSoulGameplay.FakeCamXDr = -100000;
        frames.Step();
        await Task.Yield();
        var host = (Control)soul.Node.GetParent()!;
        check(host.Name == "CryCloseupSoulHost", "current Cry cleanup probe reaches the real close-up");
        enemy.Creature.IsDead = true;
        frames.Step();
        await move.WaitAsync(Deadline);
        check(soul.Node.GetParent() == arena.Interior && soul.Node.ZIndex == 3 && soul.Node.ZAsRelative
            && arena.Node.ZIndex == 9 && arena.Node.ZAsRelative && arena.Node.Visible
            && arena.Interior.Color == DanmakuArena.FrameInteriorFill && !soul.GrazeAppear.Hold
            && host.Freed && arena.BulletField.Leases == 0,
            "current production Cry Cleanup still restores shared presentation and returns its simulation");
    }

    // Run the actual public Cry entry, enter its real close-up, suspend its next frame,
    // then let the old runner's actual finally execute after successor BeginSimulation.
    private static async Task CryCleanupAsync(CombatManager manager, Action<bool, string> check, bool successorPhase)
    {
        manager.StartCombat(new State());
        var arena = DanmakuArenaHost.Scene;
        var soul = arena.LocalSoul;
        var field = arena.BulletField;
        var room = new Control();
        room.AddChildSafely(arena.Node);
        arena.Node.AddChildSafely(arena.Interior);
        soul.ReparentTo(arena.Interior);
        arena.Node.ZIndex = 5;
        arena.Node.ZAsRelative = true;
        soul.Node.ZIndex = 2;
        var frames = new Frames();
        DanmakuFrameWait.PatternFrame = frames.Next;
        DanmakuOrangeSoulGameplay.FakeCamXDr = 0;
        var enemy = new MonsterModel();
        var old = DanmakuPhase.RunAsync(() => DanmakuCeremonialBeastCryPattern.RunDifficulty0Async(enemy, 12),
            DanmakuArenaOpenSetup.Orange());
        DanmakuOrangeSoulGameplay.FakeCamXDr = -100000;
        frames.Step();
        await Task.Yield();
        var host = (Control)soul.Node.GetParent()!;
        var dim = DanmakuScreenDim.Instances.Last();
        var slow = DanmakuWorldSlowMotion.Instances.Last();
        var prompt = DanmakuZHoldPrompt.Instances.Last();
        var rig = DanmakuCeremonialBeastRig.Instances.Last();
        check(host.Name == "CryCloseupSoulHost" && arena.Node.ZIndex != 5 && field.Leases == 1,
            "real Cry runner enters close-up and suspends before its cleanup");

        var release = new TaskCompletionSource();
        Task? successor = null;
        if (successorPhase)
        {
            DanmakuPhase.CancelCurrentCombat();
            await old.WaitAsync(Deadline);
            successor = DanmakuPhase.RunAsync(async () =>
            {
                field.BeginSimulation(new(), soul);
                await release.Task;
                field.EndSimulation();
            }, DanmakuArenaOpenConfig.Custom(new(860, 560)));
        }
        else
        {
            // Generation alone must protect a reused field even while the captured phase is current.
            successor = DanmakuPhase.RunAsync(() => release.Task);
            field.ForceEndSimulation();
            field.BeginSimulation(new(), soul);
        }
        var generation = field.SimulationGeneration;
        var newHome = new Control();
        // The successor owns these values. Test both moved soul and deferred host deletion below.
        if (successorPhase) soul.ReparentTo(newHome);
        soul.Node.Position = new(222, 111);
        soul.Node.ZIndex = 77;
        soul.Node.ZAsRelative = false;
        soul.GrazeAppear.SetHoldFrame(true);
        arena.Node.Visible = false;
        arena.Node.ZIndex = 88;
        arena.Node.ZAsRelative = false;
        arena.Interior.Color = Colors.Red;
        DanmakuOrangeSoulScroll.SetPinnedHost(newHome);
        DanmakuOrangeSoulScroll.SetGrayRodSuppressed(true);
        DanmakuOrangeSoulGameplay.WorldTimeScale = .73f;
        field.Bullets.Add(new() { CryStarRuntime = new() { Kind = DanmakuCeremonialBeastCryStarKind.Border } });
        var bullets = field.Bullets.Count;
        if (successorPhase) frames.Step();
        else { enemy.Creature.IsDead = true; frames.Step(); }
        await Task.Yield();
        if (!successorPhase) await old.WaitAsync(Deadline);
        check(soul.Node.GetParent() == (successorPhase ? newHome : host) && soul.Node.Position == new Vector2(222, 111)
            && soul.Node.ZIndex == 77 && !soul.Node.ZAsRelative && soul.GrazeAppear.Hold
            && !arena.Node.Visible && arena.Node.ZIndex == 88 && !arena.Node.ZAsRelative && arena.Interior.Color == Colors.Red,
            "actual late Cry Cleanup preserves successor soul parent/position/Z/hold and arena visibility/Z/fill");
        check(field.SimulationGeneration == generation && field.Leases == 1 && field.Bullets.Count == bullets
            && DanmakuOrangeSoulScroll.Pinned == newHome && DanmakuOrangeSoulScroll.Suppressed
            && DanmakuOrangeSoulGameplay.WorldTimeScale == .73f,
            "actual late Cry Cleanup cannot release successor simulation or change its bullets/scroll/clock");
        check(dim.Node.Freed && slow.Restored && prompt.Freed && rig.Restored && !soul.Node.Freed,
            "late Cry Cleanup still disposes privately owned dim, slowmo, prompt and rig without freeing the reused soul");
        if (!successorPhase) soul.ReparentTo(newHome);
        check(host.Freed && !soul.Node.Freed, "Cry private close-up host is freed when the shared soul has left it");
        if (!successorPhase) field.EndSimulation();
        release.SetResult();
        await successor!.WaitAsync(Deadline);
    }

    private sealed class Frames
    {
        private TaskCompletionSource<float>? _pending;
        internal Task<float> Next() => (_pending = new()).Task;
        internal void Step() { var pending = _pending; _pending = null; pending?.SetResult(.05f); }
    }
}
