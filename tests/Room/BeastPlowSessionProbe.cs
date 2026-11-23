using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;

internal static class BeastPlowSessionProbe
{
    internal static async Task RunAsync(Action<bool, string> check)
    {
        var events = new List<string>();
        var enemy = new MonsterModel();
        var player = new Creature();
        var soul = new DanmakuSoul();
        var arena = new DanmakuArena(events);
        DanmakuArenaHost.Attached = arena;
        var field = arena.BulletField;

        var rig = new DanmakuCeremonialBeastRig("real", events);
        var session = new DanmakuCeremonialBeastPlowSession(arena, soul, enemy, rig);
        session.BeginSimulation(current => events.Add(current ? "presentation" : "stale presentation"));
        var contact = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        DanmakuBulletResolveAction.Completion = contact.Task;
        session.QueueContact(player, 18, "beast.chain.contact", 3);
        var waiting = session.WaitForContactsAsync();
        check(!waiting.IsCompleted && DanmakuBulletResolveAction.Contacts.Single() ==
            (player, enemy, 18, "beast.chain.contact", 3u), "beast settlement waits for contact with the original damage and slot");
        contact.SetResult();
        await waiting;
        session.SetSpineTimeScale(rig, 0f);
        session.SetSpineTimeScale(rig, 1f);
        session.SetHitstop(true);
        session.SetHitShiftX(12f);
        session.Dispose();
        session.Dispose();
        check(events.SequenceEqual(["bounds", "begin", "presentation", "real", "end"])
            && field.Leases == 0 && session.HitFx.Cleared && rig.RestoreCount == 1,
            "beast cleanup restores presentation and the rig once before returning the field");
        check(rig.Speed == 0.75f && !DanmakuOrangeSoulGameplay.Hitstop && soul.HitShift == 0f,
            "beast cleanup restores the initial Spine speed, hitstop and soul displacement");

        events.Clear();
        var first = new DanmakuCeremonialBeastPlowSession(arena, soul, enemy, new("first", events));
        var second = new DanmakuCeremonialBeastPlowSession(arena, soul, enemy, new("second", events));
        first.BeginSimulation();
        second.BeginSimulation();
        var retired = new DanmakuCeremonialBeastRig("retired clone", events);
        var clone = new DanmakuCeremonialBeastRig("clone", events);
        first.OwnClone(retired);
        first.ReleaseClone(retired);
        first.OwnClone(clone);
        first.SetSpineTimeScale(clone, 0f);
        var firstStar = new DanmakuBullet();
        var secondStar = new DanmakuBullet();
        first.SpawnStar(firstStar, "beast.cry-clones.star", 0);
        second.SpawnStar(secondStar, "beast.plow-clones.star", 0);
        firstStar.Consumed = true;
        first.SetHitstop(true);
        first.SetHitShiftX(7f);
        second.SetHitstop(true);
        second.SetHitShiftX(9f);
        first.Dispose();
        check(events.SequenceEqual(["bounds", "begin", "bounds", "begin", "retired clone", "stars", "clone", "first", "end"])
            && retired.RestoreCount == 1 && clone.RestoreCount == 1 && clone.Speed == 0.75f,
            "beast cleanup removes stars before restoring the surviving clone and real rig");
        check(field.Leases == 1 && field.Bullets.SequenceEqual([secondStar]) && second.HasStars
            && !first.SpawnStar(firstStar, "beast.cry-clones.star", 1)
            && DanmakuOrangeSoulGameplay.Hitstop && soul.HitShift == 9f,
            "beast cleanup removes its consumed star and leaves the other session's field, stars and hitstop intact");
        second.Dispose();

        using var cancel = new CancellationTokenSource();
        var cancelled = new DanmakuCeremonialBeastPlowSession(arena, soul, enemy, new("cancelled", events));
        cancelled.BeginSimulation();
        var late = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        DanmakuBulletResolveAction.Completion = late.Task;
        DanmakuPhase.WorkCancellation = cancel.Token;
        cancelled.QueueContact(player, 12, "beast.plow.contact", 0);
        waiting = cancelled.WaitForContactsAsync();
        cancel.Cancel();
        try { await waiting; }
        catch (OperationCanceledException) { cancelled.Dispose(); }
        check(!late.Task.IsCompleted && cancelled.Rig.RestoreCount == 1 && field.Leases == 0,
            "cancelling a beast move restores its rig and releases its field while contact is pending");
        late.SetResult();
        DanmakuPhase.WorkCancellation = default;
        DanmakuBulletResolveAction.Completion = Task.CompletedTask;

        var obsolete = new DanmakuCeremonialBeastPlowSession(arena, soul, enemy, new("obsolete", events));
        obsolete.BeginSimulation();
        obsolete.SpawnStar(new DanmakuBullet(), "beast.cry-clones.star", 0);
        field.ForceEndSimulation();
        using var successor = new DanmakuCeremonialBeastPlowSession(arena, soul, enemy, new("successor", events));
        successor.BeginSimulation();
        successor.SpawnStar(secondStar, "beast.cry-clones.star", 0);
        obsolete.Dispose();
        check(field.Leases == 1 && field.Bullets.SequenceEqual([secondStar]) && obsolete.Rig.RestoreCount == 1,
            "a late beast cleanup cannot end a newer simulation of the same field");
        successor.Dispose();

        var unstarted = new DanmakuCeremonialBeastPlowSession(arena, soul, enemy, new("before begin", events));
        unstarted.Dispose();
        check(unstarted.Rig.RestoreCount == 1 && field.Leases == 0,
            "a beast cancelled before the field opens returns its prelifted rig");

        var broken = new DanmakuCeremonialBeastPlowSession(arena, soul, enemy, new("failed begin", events));
        field.FailDuringBegin = true;
        try { broken.BeginSimulation(); }
        catch (InvalidOperationException ex) when (ex.Message == "begin") { broken.Dispose(); }
        field.FailDuringBegin = false;
        check(broken.Rig.RestoreCount == 1 && field.Leases == 0,
            "a failed beast field startup returns the partially acquired simulation reference");
    }
}
